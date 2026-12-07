using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Xunit;
using Dobles = PuntoMarket.Ventas.Tests.Messaging.ConexionRabbitMqTests.InterfazSimulada;

namespace PuntoMarket.Ventas.Tests.Messaging;

public sealed class RabbitConsumerVentasTests
{
    private const string MensajeId = "A73CD2D3-8297-4CB4-8DD9-66328EBAD552";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string EventoJson() => JsonSerializer.Serialize(new
    {
        MensajeId,
        VentaId = 12,
        Usuario = " caja.ñ ",
        Motivo = "Stock insuficiente ' ñ"
    }, Json);

    [Fact]
    public async Task Declara_topologia_durable_bindings_prefetch_y_confirmacion_manual()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);

        await escenario.IniciarAsync(canal);

        VerificarTopologia(canal);
        Assert.Single(canal.Llamadas, l => l.Nombre == "BasicConsume");
        Assert.IsType<EventingBasicConsumer>(canal.Consumidor);
        Assert.False(new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion()).CrearFabrica().DispatchConsumersAsync);
    }

    [Theory]
    [InlineData("stock.descontado")]
    [InlineData("stock.fallido")]
    public async Task Deserializa_el_evento_oficial_y_resuelve_el_caso_correcto_sin_alterar_valores(string routingKey)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        await escenario.IniciarAsync(canal);

        canal.Entregar(routingKey, EventoJson());
        var decision = await canal.DecidirAsync();

        Assert.True(decision.Ack);
        Assert.Equal(1UL, decision.Etiqueta);
        Assert.Equal(1, decision.AlcancesLiberados);
        var llamada = Assert.Single(escenario.Estado.Invocaciones);
        if (routingKey == "stock.descontado")
            Assert.Equal(new StockDescontadoEvento(MensajeId, 12, " caja.ñ "), Assert.IsType<StockDescontadoEvento>(llamada.Evento));
        else
            Assert.Equal(new StockFallidoEvento(MensajeId, 12, " caja.ñ ", "Stock insuficiente ' ñ"), Assert.IsType<StockFallidoEvento>(llamada.Evento));
        Assert.Equal(1, escenario.Estado.Creados);
        Assert.Equal(1, escenario.Estado.Liberados);
    }

    [Fact]
    public async Task Un_alcance_por_mensaje_y_procesamiento_secuencial_aunque_lleguen_dos_callbacks()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var inicio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var continuar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var intentos = 0;
        escenario.Estado.Accion = async (_, ct) =>
        {
            if (Interlocked.Increment(ref intentos) == 1)
            {
                inicio.TrySetResult();
                await continuar.Task.WaitAsync(ct);
            }
        };
        await escenario.IniciarAsync(canal);
        canal.Entregar("stock.descontado", EventoJson(), 1);
        await inicio.Task.WaitAsync(TimeSpan.FromSeconds(5));
        canal.Entregar("stock.fallido", EventoJson(), 2);
        Assert.Equal(1, escenario.Estado.Creados);
        Assert.Empty(canal.DecisionesObservadas);

        continuar.TrySetResult();
        Assert.Equal(1UL, (await canal.DecidirAsync()).Etiqueta);
        Assert.Equal(2UL, (await canal.DecidirAsync()).Etiqueta);

        Assert.Equal(2, escenario.Estado.Creados);
        Assert.Equal(2, escenario.Estado.Liberados);
        Assert.Equal(2, escenario.Estado.Invocaciones.Select(i => i.Alcance).Distinct().Count());
    }

    public static IEnumerable<object[]> EntregasInvalidas()
    {
        yield return ["desconocido", EventoJson()];
        yield return ["Stock.Descontado", EventoJson()];
        foreach (var json in new[] { "no es JSON", "null", "[]", "123", "{}" })
            yield return ["stock.descontado", json];
        foreach (var id in new string?[] { null, "", "no-guid", Guid.Empty.ToString() })
            yield return ["stock.descontado", JsonSerializer.Serialize(new { MensajeId = id, VentaId = 12, Usuario = "caja" }, Json)];
        foreach (var id in new[] { 0, -1 })
            yield return ["stock.descontado", JsonSerializer.Serialize(new { MensajeId, VentaId = id, Usuario = "caja" }, Json)];
        foreach (var usuario in new string?[] { null, "", "   " })
            yield return ["stock.descontado", JsonSerializer.Serialize(new { MensajeId, VentaId = 12, Usuario = usuario }, Json)];
        foreach (var motivo in new string?[] { null, "", "   " })
            yield return ["stock.fallido", JsonSerializer.Serialize(new { MensajeId, VentaId = 12, Usuario = "caja", Motivo = motivo }, Json)];
    }

    [Theory]
    [MemberData(nameof(EntregasInvalidas))]
    public async Task Mensajes_invalidos_se_rechazan_sin_requeue_ni_resolver_casos(string ruta, string json)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        await escenario.IniciarAsync(canal);

        canal.Entregar(ruta, json);
        var decision = await canal.DecidirAsync();

        Assert.False(decision.Ack);
        Assert.False(decision.Requeue);
        Assert.Empty(escenario.Estado.Invocaciones);
        Assert.Equal(0, escenario.Estado.Creados);
    }

    [Fact]
    public async Task Error_permanente_rechaza_sin_ack_y_no_expone_el_mensaje_de_la_excepcion()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        escenario.Estado.Accion = (_, _) => throw new InvalidOperationException("Password=secreto-simulado");
        await escenario.IniciarAsync(canal);

        canal.Entregar("stock.descontado", EventoJson());
        var decision = await canal.DecidirAsync();

        Assert.False(decision.Ack);
        Assert.False(decision.Requeue);
        Assert.Single(escenario.Estado.Invocaciones);
        Assert.Equal(1, escenario.Estado.Liberados);
        Assert.Contains(escenario.Logger.Mensajes, m => m.Contains(nameof(InvalidOperationException), StringComparison.Ordinal));
        Assert.DoesNotContain(escenario.Logger.Mensajes, m => m.Contains("secreto-simulado", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("io")]
    [InlineData("socket")]
    public async Task Error_transitorio_agota_tres_intentos_sin_reencolar(string tipo)
    {
        var canal = new CanalSimulado();
        var pausas = new List<TimeSpan>();
        await using var escenario = new Escenario((duracion, ct) =>
        {
            Assert.True(ct.CanBeCanceled);
            pausas.Add(duracion);
            return Task.CompletedTask;
        }, canal);
        escenario.Estado.Accion = (_, _) => throw tipo switch
        {
            "timeout" => new TimeoutException(),
            "io" => new IOException(),
            _ => new SocketException((int)SocketError.ConnectionRefused)
        };
        await escenario.IniciarAsync(canal);

        canal.Entregar("stock.descontado", EventoJson());
        var decision = await canal.DecidirAsync();

        Assert.False(decision.Ack);
        Assert.False(decision.Requeue);
        Assert.Equal(3, escenario.Estado.Invocaciones.Count);
        Assert.Equal(3, escenario.Estado.Creados);
        Assert.Equal(3, escenario.Estado.Liberados);
        Assert.Equal(new[] { TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(2) }, pausas);
        var primero = escenario.Estado.Invocaciones.First().Evento;
        Assert.All(escenario.Estado.Invocaciones, llamada => Assert.Same(primero, llamada.Evento));
    }

    [Fact]
    public async Task Fallo_transitorio_seguido_de_exito_confirma_una_sola_vez()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario((_, _) => Task.CompletedTask, canal);
        var intentos = 0;
        escenario.Estado.Accion = (_, _) => ++intentos == 1 ? Task.FromException(new TimeoutException()) : Task.CompletedTask;
        await escenario.IniciarAsync(canal);

        canal.Entregar("stock.fallido", EventoJson());
        Assert.True((await canal.DecidirAsync()).Ack);

        Assert.Equal(2, intentos);
        Assert.Single(canal.DecisionesObservadas);
        Assert.Equal(2, escenario.Estado.Liberados);
    }

    [Fact]
    public async Task Detencion_durante_un_caso_de_uso_deja_la_entrega_sin_confirmar_y_libera_recursos()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var inicio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        escenario.Estado.Accion = async (_, ct) =>
        {
            inicio.TrySetResult();
            await Task.Delay(Timeout.InfiniteTimeSpan, ct);
        };
        await escenario.IniciarAsync(canal);
        canal.Entregar("stock.descontado", EventoJson());
        await inicio.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await escenario.DetenerAsync();

        Assert.Empty(canal.DecisionesObservadas);
        Assert.Equal(1, escenario.Estado.Liberados);
        VerificarCierre(canal, cancelaciones: 1);
    }

    [Fact]
    public async Task Detencion_durante_pausa_de_reintento_no_confirma_ni_reencola()
    {
        var canal = new CanalSimulado();
        var enPausa = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var escenario = new Escenario((_, ct) =>
        {
            enPausa.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, ct);
        }, canal);
        escenario.Estado.Accion = (_, _) => throw new TimeoutException();
        await escenario.IniciarAsync(canal);
        canal.Entregar("stock.descontado", EventoJson());
        await enPausa.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await escenario.DetenerAsync();

        Assert.Single(escenario.Estado.Invocaciones);
        Assert.Empty(canal.DecisionesObservadas);
        VerificarCierre(canal, cancelaciones: 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recupera_canal_y_suscripcion_tras_cierre_o_cancelacion_del_broker(bool cancelar)
    {
        var primero = new CanalSimulado();
        var segundo = new CanalSimulado();
        var pausas = new List<TimeSpan>();
        await using var escenario = new Escenario((duracion, _) => { pausas.Add(duracion); return Task.CompletedTask; }, primero, segundo);
        await escenario.IniciarAsync(primero);

        if (cancelar) primero.CancelarDesdeBroker(); else primero.CerrarDesdeBroker();
        await segundo.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, primero.Liberaciones);
        Assert.Equal(0, primero.SuscripcionesDeCierre);
        VerificarTopologia(segundo);
        Assert.Equal(2, escenario.Aperturas);
        Assert.Equal(new[] { TimeSpan.FromSeconds(3) }, pausas);
        Assert.Single(segundo.Llamadas, l => l.Nombre == "BasicConsume");
        await escenario.DetenerAsync();
        VerificarCierre(segundo, cancelaciones: 1);
    }

    [Fact]
    public async Task Fallo_del_ACK_recupera_el_canal_sin_repetir_localmente_el_caso_de_uso()
    {
        var primero = new CanalSimulado { ErrorAck = new IOException("Fallo de ACK simulado.") };
        var segundo = new CanalSimulado();
        await using var escenario = new Escenario((_, _) => Task.CompletedTask, primero, segundo);
        await escenario.IniciarAsync(primero);

        primero.Entregar("stock.descontado", EventoJson());
        await segundo.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Single(escenario.Estado.Invocaciones);
        Assert.Single(primero.Llamadas, l => l.Nombre == "BasicAck");
        Assert.Empty(primero.DecisionesObservadas);
        Assert.Equal(1, primero.Liberaciones);
    }

    [Theory]
    [InlineData("ExchangeDeclare")]
    [InlineData("QueueDeclare")]
    [InlineData("QueueBind")]
    [InlineData("BasicQos")]
    [InlineData("BasicConsume")]
    public async Task Fallo_de_configuracion_del_canal_libera_antes_de_reconectar(string etapa)
    {
        var primero = new CanalSimulado { EtapaConError = etapa };
        var segundo = new CanalSimulado();
        await using var escenario = new Escenario((_, _) => Task.CompletedTask, primero, segundo);

        await escenario.Consumidor.StartAsync(default);
        await segundo.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));

        Assert.Equal(1, primero.Liberaciones);
        Assert.Equal(0, primero.SuscripcionesDeCierre);
        Assert.Equal(2, escenario.Aperturas);
    }

    [Fact]
    public async Task Recuperacion_agota_cinco_intentos_con_pausas_y_expone_el_fallo_del_servicio()
    {
        var intentos = 0;
        var pausas = 0;
        await using var escenario = new Escenario((_, _) => { pausas++; return Task.CompletedTask; });
        escenario.AbrirAlternativo = _ => { intentos++; throw new IOException("Fallo simulado."); };

        await escenario.Consumidor.StartAsync(default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => escenario.Consumidor.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5)));

        Assert.Equal(5, intentos);
        Assert.Equal(4, pausas);
    }

    [Fact]
    public async Task Recuperacion_pausada_se_cancela_al_detener_sin_intentos_adicionales()
    {
        var pausa = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var escenario = new Escenario((_, ct) =>
        {
            pausa.TrySetResult();
            return Task.Delay(Timeout.InfiniteTimeSpan, ct);
        });
        escenario.AbrirAlternativo = _ => throw new IOException("Fallo simulado.");
        await escenario.Consumidor.StartAsync(default);
        await pausa.Task.WaitAsync(TimeSpan.FromSeconds(5));

        await escenario.DetenerAsync();

        Assert.Equal(1, escenario.Aperturas);
    }

    [Fact]
    public async Task Constructor_publico_reutiliza_conexion_y_detener_no_la_dispone()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var liberacionesConexion = 0;
        var opciones = new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion());
        var simulada = Dobles.Crear<IConnection>((metodo, _) => metodo.Name switch
        {
            "get_IsOpen" => true,
            "CreateModel" => canal.Modelo,
            "Abort" => null,
            "Dispose" => Liberar(),
            _ => throw new NotSupportedException(metodo.Name)
        });
        using var conexion = new ConexionRabbitMq(opciones, () => simulada,
            (_, _) => throw new Xunit.Sdk.XunitException("No debe reintentar."),
            Microsoft.Extensions.Logging.Abstractions.NullLogger<ConexionRabbitMq>.Instance);
        using var consumidor = new RabbitConsumerVentas(conexion, opciones, escenario.Proveedor.GetRequiredService<IServiceScopeFactory>(), escenario.Logger);
        await consumidor.StartAsync(default);
        await canal.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));

        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await consumidor.StopAsync(limite.Token);

        Assert.Equal(0, liberacionesConexion);
        VerificarCierre(canal, cancelaciones: 1);
        object? Liberar() { liberacionesConexion++; return null; }
    }

    private static void VerificarTopologia(CanalSimulado canal)
    {
        var exchange = Assert.Single(canal.Llamadas, l => l.Nombre == "ExchangeDeclare").Argumentos;
        Assert.Equal(new object?[] { "saga.exchange", ExchangeType.Topic, true, false, null }, exchange);
        var cola = Assert.Single(canal.Llamadas, l => l.Nombre == "QueueDeclare").Argumentos;
        Assert.Equal(new object?[] { "ventas.queue", true, false, false, null }, cola);
        var bindings = canal.Llamadas.Where(l => l.Nombre == "QueueBind").ToArray();
        Assert.Equal(2, bindings.Length);
        Assert.Equal(new object?[] { "ventas.queue", "saga.exchange", "stock.descontado", null }, bindings[0].Argumentos);
        Assert.Equal(new object?[] { "ventas.queue", "saga.exchange", "stock.fallido", null }, bindings[1].Argumentos);
        Assert.Equal(new object?[] { 0U, (ushort)1, false }, Assert.Single(canal.Llamadas, l => l.Nombre == "BasicQos").Argumentos);
        var consumir = Assert.Single(canal.Llamadas, l => l.Nombre == "BasicConsume").Argumentos;
        Assert.Equal("ventas.queue", consumir[0]);
        Assert.Equal(false, consumir[1]);
    }

    private static void VerificarCierre(CanalSimulado canal, int cancelaciones)
    {
        Assert.Equal(cancelaciones, canal.Llamadas.Count(l => l.Nombre == "BasicCancel"));
        Assert.Equal(1, canal.Liberaciones);
        Assert.Equal(0, canal.SuscripcionesDeCierre);
    }

    private sealed class EstadoDePrueba
    {
        public int Creados;
        public int Liberados;
        public ConcurrentQueue<(object Evento, int Alcance)> Invocaciones { get; } = new();
        public Func<object, CancellationToken, Task> Accion { get; set; } = (_, _) => Task.CompletedTask;
    }

    private sealed class CasosDePrueba : IProcesarStockDescontado, IProcesarStockFallido, IAsyncDisposable
    {
        private readonly EstadoDePrueba estado;
        private readonly int alcance;
        public CasosDePrueba(EstadoDePrueba estado) { this.estado = estado; alcance = Interlocked.Increment(ref estado.Creados); }
        public Task EjecutarAsync(StockDescontadoEvento evento, CancellationToken ct) => Ejecutar(evento, ct);
        public Task EjecutarAsync(StockFallidoEvento evento, CancellationToken ct) => Ejecutar(evento, ct);
        private Task Ejecutar(object evento, CancellationToken ct)
        {
            estado.Invocaciones.Enqueue((evento, alcance));
            return estado.Accion(evento, ct);
        }
        public ValueTask DisposeAsync() { Interlocked.Increment(ref estado.Liberados); return ValueTask.CompletedTask; }
    }

    private sealed class Escenario : IAsyncDisposable
    {
        public EstadoDePrueba Estado { get; } = new();
        public LoggerDePrueba Logger { get; } = new();
        public ServiceProvider Proveedor { get; }
        public RabbitConsumerVentas Consumidor { get; }
        public int Aperturas;
        public Func<CancellationToken, IModel>? AbrirAlternativo { get; set; }
        public Escenario(params CanalSimulado[] canales) : this(Task.Delay, canales) { }
        public Escenario(Func<TimeSpan, CancellationToken, Task> esperar, params CanalSimulado[] canales)
        {
            var servicios = new ServiceCollection();
            servicios.AddScoped<IProcesarStockDescontado>(_ => new CasosDePrueba(Estado));
            servicios.AddScoped<IProcesarStockFallido>(_ => new CasosDePrueba(Estado));
            Proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            var disponibles = new ConcurrentQueue<CanalSimulado>(canales);
            Consumidor = new RabbitConsumerVentas(ct =>
            {
                Interlocked.Increment(ref Aperturas);
                if (AbrirAlternativo is not null) return AbrirAlternativo(ct);
                if (!disponibles.TryDequeue(out var canal)) throw new IOException("No hay otro canal simulado.");
                canal.AlcancesLiberados = () => Estado.Liberados;
                return canal.Modelo;
            }, new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion()), Proveedor.GetRequiredService<IServiceScopeFactory>(), Logger, esperar);
        }
        public async Task IniciarAsync(CanalSimulado canal)
        {
            await Consumidor.StartAsync(default);
            await canal.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));
        }
        public async Task DetenerAsync()
        {
            using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            await Consumidor.StopAsync(limite.Token);
        }
        public async ValueTask DisposeAsync()
        {
            try
            {
                if (Consumidor.ExecuteTask?.IsFaulted != true) await DetenerAsync();
            }
            finally
            {
                Consumidor.Dispose();
                await Proveedor.DisposeAsync();
            }
        }
    }

    private sealed class LoggerDePrueba : ILogger<RabbitConsumerVentas>
    {
        public ConcurrentQueue<string> Mensajes { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Mensajes.Enqueue(formatter(state, exception));
    }

    private sealed record Decision(bool Ack, ulong Etiqueta, bool Requeue, int AlcancesLiberados);

    private sealed class CanalSimulado
    {
        private EventHandler<ShutdownEventArgs>? cierre;
        private readonly Channel<Decision> decisiones = Channel.CreateUnbounded<Decision>();
        public ConcurrentQueue<(string Nombre, object?[] Argumentos)> Llamadas { get; } = new();
        public ConcurrentQueue<Decision> DecisionesObservadas { get; } = new();
        public TaskCompletionSource Suscrito { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public IModel Modelo { get; }
        public IBasicConsumer? Consumidor { get; private set; }
        public Func<int> AlcancesLiberados { get; set; } = () => 0;
        public bool Abierto { get; private set; } = true;
        public int Liberaciones { get; private set; }
        public int SuscripcionesDeCierre => cierre?.GetInvocationList().Length ?? 0;
        public string? EtapaConError { get; init; }
        public Exception? ErrorAck { get; init; }
        public CanalSimulado()
        {
            Modelo = Dobles.Crear<IModel>((metodo, argumentos) =>
            {
                var args = argumentos ?? [];
                Llamadas.Enqueue((metodo.Name, args));
                if (metodo.Name == EtapaConError) throw new IOException("Error de configuración simulado.");
                switch (metodo.Name)
                {
                    case "get_IsOpen": return Abierto;
                    case "add_ModelShutdown": cierre += (EventHandler<ShutdownEventArgs>)args[0]!; return null;
                    case "remove_ModelShutdown": cierre -= (EventHandler<ShutdownEventArgs>)args[0]!; return null;
                    case "ExchangeDeclare":
                    case "QueueBind":
                    case "BasicQos":
                    case "BasicCancel": return null;
                    case "QueueDeclare": return new QueueDeclareOk("ventas.queue", 0, 0);
                    case "BasicConsume":
                        Consumidor = (IBasicConsumer)args[6]!;
                        Consumidor.HandleBasicConsumeOk("ventas-tag");
                        Suscrito.TrySetResult();
                        return "ventas-tag";
                    case "BasicAck":
                        if (ErrorAck is not null) throw ErrorAck;
                        Decidir(new Decision(true, (ulong)args[0]!, false, AlcancesLiberados()));
                        return null;
                    case "BasicNack":
                        Decidir(new Decision(false, (ulong)args[0]!, (bool)args[2]!, AlcancesLiberados()));
                        return null;
                    case "Dispose": Abierto = false; Liberaciones++; return null;
                    default: throw new NotSupportedException(metodo.Name);
                }
            });
        }
        private void Decidir(Decision decision)
        {
            DecisionesObservadas.Enqueue(decision);
            decisiones.Writer.TryWrite(decision);
        }
        public Task<Decision> DecidirAsync() => decisiones.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5));
        public void Entregar(string routingKey, string json, ulong etiqueta = 1) =>
            Consumidor!.HandleBasicDeliver("ventas-tag", etiqueta, false, "saga.exchange", routingKey, null!, Encoding.UTF8.GetBytes(json));
        public void CerrarDesdeBroker()
        {
            Abierto = false;
            cierre?.Invoke(Modelo, new ShutdownEventArgs(ShutdownInitiator.Peer, 320, "Cierre simulado."));
        }
        public void CancelarDesdeBroker() => Consumidor!.HandleBasicCancel("ventas-tag");
    }
}
