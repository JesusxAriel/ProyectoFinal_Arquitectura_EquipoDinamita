using System.Collections.Concurrent;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Domain;
using PuntoMarket.Productos.Adapters.In.Messaging;
using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging.Integration;

[Collection(ColeccionRabbitMqPrueba.Nombre)]
[Trait("Categoria", "IntegracionRabbitMq")]
public sealed class RabbitConsumerProductosIntegrationTests
{
    [RabbitMqFact]
    public async Task Eventos_reales_conservan_campos_y_scopes_y_solo_reciben_ACK_despues_del_exito()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionConsumidor.CrearAsync(entorno, Modo.Bloqueado);
        var cola = await entorno.LeerAsync("queues/%2F/productos.queue");
        Assert.True(cola.GetProperty("durable").GetBoolean());
        var consumidor = Assert.Single(cola.GetProperty("consumer_details").EnumerateArray());
        Assert.True(consumidor.GetProperty("ack_required").GetBoolean());
        Assert.Equal(1, consumidor.GetProperty("prefetch_count").GetInt32());
        var bindings = await entorno.LeerAsync("bindings/%2F/e/saga.exchange/q/productos.queue");
        Assert.Equal(new[] { "venta.anulada", "venta.creada" },
            bindings.EnumerateArray().Select(b => b.GetProperty("routing_key").GetString()).OrderBy(k => k));

        object[] eventos =
        [
            new VentaCreadaEvento(Guid.NewGuid().ToString(), 12, " caja.ñ ", [new LineaEvento(3, 2), new LineaEvento(7, 1)]),
            new VentaAnuladaEvento(Guid.NewGuid().ToString(), 23, "otro.usuario", "Corrección ' ñ.", [new LineaEvento(3, 2)])
        ];
        for (var i = 0; i < eventos.Length; i++)
        {
            entorno.Enviar(i == 0 ? "venta.creada" : "venta.anulada", eventos[i]);
            var invocacion = await sesion.SiguienteAsync();
            Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(eventos[i], eventos[i].GetType(), EntornoRabbitMqPrueba.Json), JsonSerializer.SerializeToElement(invocacion.Evento, invocacion.Evento.GetType(), EntornoRabbitMqPrueba.Json)));
            Assert.False(invocacion.Liberado.Task.IsCompleted);
            await entorno.EsperarMetricaAsync("messages_unacknowledged", 1);
            var pendiente = await entorno.LeerAsync("queues/%2F/productos.queue");
            if (pendiente.TryGetProperty("message_stats", out var estadisticas) && estadisticas.TryGetProperty("ack", out var ack))
                Assert.Equal(i, ack.GetInt32());
            invocacion.Continuar.TrySetResult();
            await invocacion.Liberado.Task.WaitAsync(entorno.Ct);
            await entorno.EsperarAckAsync(i + 1);
        }

        Assert.Equal(2, sesion.Registro.Invocaciones.Count);
        Assert.Equal(2, sesion.Registro.Invocaciones.Select(i => i.ScopeId).Distinct().Count());
        Assert.All(sesion.Registro.Invocaciones, i => Assert.True(i.Liberado.Task.IsCompletedSuccessfully));
        // Cerrar el canal reencolaría cualquier entrega sin ACK. La consulta AMQP evita
        // depender del último muestreo de contadores de una cola que acaba de quedar ociosa.
        await sesion.DetenerAsync();
        Assert.Equal(0u, entorno.Sonda.QueueDeclarePassive(EntornoRabbitMqPrueba.ColaProductos).MessageCount);
        Assert.Null(entorno.Sonda.BasicGet(EntornoRabbitMqPrueba.ColaProductos, autoAck: true));
    }

    [RabbitMqTheory]
    [InlineData("{")]
    [InlineData("null")]
    [InlineData("{\"mensajeId\":123,\"ventaId\":12,\"usuario\":\"caja\"}")]
    public async Task Mensajes_invalidos_son_rechazados_sin_resolver_casos_ni_reencolar(string json)
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionConsumidor.CrearAsync(entorno, Modo.Exito);

        entorno.EnviarJson("venta.creada", json);

        EntornoRabbitMqPrueba.VerificarRechazo(await entorno.RecibirAsync(sesion.ColaRechazos));
        Assert.Empty(sesion.Registro.Invocaciones);
        Assert.Equal(0, sesion.Registro.ScopesCreados);
        await entorno.EsperarMetricaAsync("messages_unacknowledged", 0);
        await entorno.EsperarMetricaAsync("messages_ready", 0);
    }

    [RabbitMqTheory]
    [InlineData(false, 1)]
    [InlineData(true, 1)]
    public async Task Excepciones_generan_rechazo_real_con_un_solo_intento_sin_requeue(bool transitorio, int esperados)
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionConsumidor.CrearAsync(entorno, transitorio ? Modo.Transitorio : Modo.Permanente);
        var evento = new VentaAnuladaEvento(Guid.NewGuid().ToString(), 12, "caja.ñ", "Corrección.", [new LineaEvento(3, 2)]);

        entorno.Enviar("venta.anulada", evento);

        EntornoRabbitMqPrueba.VerificarRechazo(await entorno.RecibirAsync(sesion.ColaRechazos));
        Assert.Equal(esperados, sesion.Registro.Invocaciones.Count);
        Assert.Equal(esperados, sesion.Registro.ScopesCreados);
        Assert.Equal(esperados, sesion.Registro.Invocaciones.Select(i => i.ScopeId).Distinct().Count());
        Assert.All(sesion.Registro.Invocaciones, i =>
        {
            Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(evento, EntornoRabbitMqPrueba.Json), JsonSerializer.SerializeToElement(i.Evento, i.Evento.GetType(), EntornoRabbitMqPrueba.Json)));
            Assert.True(i.Liberado.Task.IsCompletedSuccessfully);
        });
    }

    [RabbitMqFact]
    public async Task Cancelar_durante_el_procesamiento_libera_scope_y_canal_sin_confirmar_la_entrega()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionConsumidor.CrearAsync(entorno, Modo.Bloqueado);
        var evento = new VentaCreadaEvento(Guid.NewGuid().ToString(), 12, "caja.ñ", [new LineaEvento(3, 2)]);
        entorno.Enviar("venta.creada", evento);
        var invocacion = await sesion.SiguienteAsync();
        await entorno.EsperarMetricaAsync("messages_unacknowledged", 1);

        await sesion.DetenerAsync();

        Assert.True(invocacion.Liberado.Task.IsCompletedSuccessfully);
        Assert.True(sesion.Consumidor.ExecuteTask!.IsCompletedSuccessfully);
        await entorno.EsperarMetricaAsync("consumers", 0);
        var devuelto = await entorno.RecibirAsync(EntornoRabbitMqPrueba.ColaProductos);
        Assert.True(devuelto.Redelivered);
        using var json = JsonDocument.Parse(devuelto.Body);
        Assert.Equal(evento.MensajeId, json.RootElement.GetProperty("mensajeId").GetString());
        Assert.Equal(0u, entorno.Sonda.QueueDeclarePassive(sesion.ColaRechazos).MessageCount);
    }

    [RabbitMqFact]
    public async Task Desconexion_real_recupera_la_suscripcion_y_confirma_nuevas_entregas()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionConsumidor.CrearAsync(entorno, Modo.Exito);
        var cola = await entorno.LeerAsync("queues/%2F/productos.queue");
        var anterior = Assert.Single(cola.GetProperty("consumer_details").EnumerateArray())
            .GetProperty("channel_details").GetProperty("name").GetString();
        await entorno.CerrarConexionProductivaAsync();
        await entorno.EsperarAsync(async () =>
        {
            var actual = await entorno.LeerAsync("queues/%2F/productos.queue");
            var consumidores = actual.GetProperty("consumer_details");
            return consumidores.GetArrayLength() == 1 &&
                consumidores[0].GetProperty("channel_details").GetProperty("name").GetString() != anterior;
        }, "suscripción en una nueva conexión");
        entorno.Enviar("venta.creada", new VentaCreadaEvento(Guid.NewGuid().ToString(), 12, "caja.ñ", [new(3, 2)]));
        var llamada = await sesion.SiguienteAsync();
        await llamada.Liberado.Task.WaitAsync(entorno.Ct);
        await entorno.EsperarAckAsync(1);
        Assert.Single(sesion.Registro.Invocaciones);
        await sesion.DetenerAsync();
        entorno.VerificarSinEntregasPendientes();
    }

    private enum Modo { Exito, Bloqueado, Transitorio, Permanente }

    private sealed class Invocacion(object evento, Guid scopeId)
    {
        public object Evento { get; } = evento;
        public Guid ScopeId { get; } = scopeId;
        public TaskCompletionSource Continuar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Liberado { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class Registro(Modo modo)
    {
        public ConcurrentQueue<Invocacion> Invocaciones { get; } = new();
        public Channel<Invocacion> Llegadas { get; } = Channel.CreateUnbounded<Invocacion>();
        public int ScopesCreados;

        public async Task<Result> EjecutarAsync(Invocacion invocacion, CancellationToken ct)
        {
            Invocaciones.Enqueue(invocacion);
            Llegadas.Writer.TryWrite(invocacion);
            if (modo == Modo.Transitorio) throw new IOException("Fallo transitorio de prueba.");
            if (modo == Modo.Permanente) throw new InvalidOperationException("Fallo permanente de prueba.");
            if (modo == Modo.Bloqueado) await invocacion.Continuar.Task.WaitAsync(ct);
            return Result.Success();
        }
    }

    // Falsos únicamente en los puertos de Application: no implementan saga ni idempotencia.
    private sealed class CasoFalso(Registro registro) : IProcesarVentaCreada, IProcesarVentaAnulada, IAsyncDisposable
    {
        private readonly Guid scopeId = Guid.NewGuid();
        private Invocacion? invocacion;
        public Task<Result> EjecutarAsync(VentaCreadaEvento evento, CancellationToken ct) => Ejecutar(evento, ct);
        public Task<Result> EjecutarAsync(VentaAnuladaEvento evento, CancellationToken ct) => Ejecutar(evento, ct);
        private Task<Result> Ejecutar(object evento, CancellationToken ct)
        {
            invocacion = new Invocacion(evento, scopeId);
            return registro.EjecutarAsync(invocacion, ct);
        }
        public ValueTask DisposeAsync()
        {
            invocacion?.Liberado.TrySetResult();
            return ValueTask.CompletedTask;
        }
    }

    private sealed class SesionConsumidor : IAsyncDisposable
    {
        private readonly ServiceProvider servicios;
        private bool detenido;
        public Registro Registro { get; }
        public RabbitConsumerProductos Consumidor { get; }
        public string ColaRechazos { get; }
        private readonly EntornoRabbitMqPrueba entorno;

        private SesionConsumidor(EntornoRabbitMqPrueba entorno, Modo modo, string rechazos)
        {
            this.entorno = entorno;
            ColaRechazos = rechazos;
            Registro = new Registro(modo);
            var coleccion = new ServiceCollection();
            coleccion.AddSingleton(entorno.Conexion);
            coleccion.AddSingleton(entorno.Opciones);
            coleccion.AddScoped<IProcesarVentaCreada>(_ => CrearCaso());
            coleccion.AddScoped<IProcesarVentaAnulada>(_ => CrearCaso());
            coleccion.AddProductosMensajeria(new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build());
            servicios = coleccion.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            Consumidor = Assert.IsType<RabbitConsumerProductos>(Assert.Single(servicios.GetServices<IHostedService>()));
        }

        private CasoFalso CrearCaso()
        {
            Interlocked.Increment(ref Registro.ScopesCreados);
            return new CasoFalso(Registro);
        }

        public static async Task<SesionConsumidor> CrearAsync(EntornoRabbitMqPrueba entorno, Modo modo)
        {
            var sesion = new SesionConsumidor(entorno, modo, await entorno.PrepararConsumidorAsync());
            try
            {
                await sesion.Consumidor.StartAsync(entorno.Ct);
                await entorno.EsperarSuscripcionAsync();
                return sesion;
            }
            catch { await sesion.DisposeAsync(); throw; }
        }

        public async Task<Invocacion> SiguienteAsync() => await Registro.Llegadas.Reader.ReadAsync(entorno.Ct);

        public async Task DetenerAsync()
        {
            if (detenido) return;
            using var cierre = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Consumidor.StopAsync(cierre.Token);
            await Consumidor.ExecuteTask!.WaitAsync(cierre.Token);
            detenido = true;
        }

        public async ValueTask DisposeAsync()
        {
            try { await DetenerAsync(); }
            finally { await servicios.DisposeAsync(); }
        }
    }
}
