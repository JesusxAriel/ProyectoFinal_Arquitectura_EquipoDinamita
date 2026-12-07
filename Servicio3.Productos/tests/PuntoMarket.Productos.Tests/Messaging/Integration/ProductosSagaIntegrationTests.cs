using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PuntoMarket.Productos.Adapters.In.Messaging;
using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Application.UseCases;
using PuntoMarket.Productos.Domain;
using PuntoMarket.Productos.Tests.UseCases;
using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging.Integration;

// Broker y componentes reales; stock y mensajes procesados solo existen en memoria.
[Collection(ColeccionRabbitMqPrueba.Nombre)]
[Trait("Categoria", "IntegracionRabbitMq")]
public sealed class ProductosSagaIntegrationTests
{
    [RabbitMqFact]
    public async Task Venta_creada_descontada_publica_respuesta_registra_original_y_recibe_ACK()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionSaga.CrearAsync(entorno);
        entorno.Enviar("venta.creada", Creada());
        var respuesta = await entorno.RecibirAsync(sesion.Observacion);
        var id = respuesta.BasicProperties.MessageId;
        Assert.True(Guid.TryParse(id, out var guid) && guid != Guid.Empty);
        Assert.NotEqual(Guid.Parse(DoblesProcesamientoVentas.MensajeId), guid);
        RabbitPublisherIntegrationTests.VerificarMensaje(respuesta, "stock.descontado",
            new StockDescontadoEvento(id, 12, DoblesProcesamientoVentas.Usuario));
        await entorno.EsperarAckAsync(1);
        Assert.Equal(8, sesion.Estado.Stock.Cantidades[3]);
        Assert.Equal(4, sesion.Estado.Stock.Cantidades[7]);
        Assert.Contains(DoblesProcesamientoVentas.MensajeId, sesion.Estado.Mensajes.Procesados);
        Assert.Equal(new[] { "consultar", "descontar", "marcar" }, sesion.Estado.Orden);
        await sesion.DetenerAsync();
        entorno.VerificarSinEntregasPendientes();
    }

    [RabbitMqFact]
    public async Task Stock_insuficiente_publica_motivo_sin_descuentos_parciales_y_confirma_el_original()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionSaga.CrearAsync(entorno);
        entorno.Enviar("venta.creada", DoblesProcesamientoVentas.Creada(new(3, 2), new(7, 6)));
        var respuesta = await entorno.RecibirAsync(sesion.Observacion);
        RabbitPublisherIntegrationTests.VerificarMensaje(respuesta, "stock.fallido",
            new StockFallidoEvento(respuesta.BasicProperties.MessageId, 12, DoblesProcesamientoVentas.Usuario,
                "Stock insuficiente del producto 7."));
        Assert.True(Guid.TryParse(respuesta.BasicProperties.MessageId, out var id) && id != Guid.Empty);
        Assert.NotEqual(Guid.Parse(DoblesProcesamientoVentas.MensajeId), id);
        await entorno.EsperarAckAsync(1);
        Assert.Equal(10, sesion.Estado.Stock.Cantidades[3]);
        Assert.Equal(5, sesion.Estado.Stock.Cantidades[7]);
        Assert.Contains(DoblesProcesamientoVentas.MensajeId, sesion.Estado.Mensajes.Procesados);
        await sesion.DetenerAsync();
        entorno.VerificarSinEntregasPendientes();
    }

    [RabbitMqFact]
    public async Task Venta_anulada_restaura_registra_y_confirma_sin_publicar_stock()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionSaga.CrearAsync(entorno);
        sesion.Estado.Stock.Cantidades[3] = 8;
        sesion.Estado.Stock.Cantidades[7] = 4;
        entorno.Enviar("venta.anulada", Anulada());
        await entorno.EsperarAckAsync(1);
        Assert.Equal(10, sesion.Estado.Stock.Cantidades[3]);
        Assert.Equal(5, sesion.Estado.Stock.Cantidades[7]);
        Assert.Equal(new[] { "consultar", "restaurar", "marcar" }, sesion.Estado.Orden);
        Assert.Contains(DoblesProcesamientoVentas.MensajeId, sesion.Estado.Mensajes.Procesados);
        await sesion.DetenerAsync();
        entorno.VerificarSinEntregasPendientes();
        Assert.Null(entorno.Sonda.BasicGet(sesion.Observacion, autoAck: true));
    }

    [RabbitMqTheory]
    [InlineData("venta.creada")]
    [InlineData("venta.anulada")]
    public async Task Duplicado_terminado_recibe_otro_ACK_sin_repetir_stock_ni_publicacion(string ruta)
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionSaga.CrearAsync(entorno);
        object evento = ruta == "venta.creada" ? Creada() : Anulada();
        entorno.Enviar(ruta, evento);
        await entorno.EsperarAckAsync(1);
        if (ruta == "venta.creada")
            Assert.Equal("stock.descontado", (await entorno.RecibirAsync(sesion.Observacion)).RoutingKey);
        var antes = sesion.Estado.Stock.Cantidades.ToDictionary(p => p.Key, p => p.Value);
        entorno.Enviar(ruta, evento);
        await entorno.EsperarAckAsync(2);
        Assert.Equal(antes.OrderBy(p => p.Key), sesion.Estado.Stock.Cantidades.OrderBy(p => p.Key));
        Assert.Equal(2, sesion.Estado.Mensajes.Consultados.Count);
        Assert.Single(sesion.Estado.Orden, p => p == (ruta == "venta.creada" ? "descontar" : "restaurar"));
        Assert.Single(sesion.Estado.Orden, p => p == "marcar");
        await sesion.DetenerAsync();
        entorno.VerificarSinEntregasPendientes();
        Assert.Null(entorno.Sonda.BasicGet(sesion.Observacion, autoAck: true));
    }

    [RabbitMqTheory]
    [InlineData("excepcion")]
    [InlineData("resultado")]
    [InlineData("registro")]
    public async Task Fallo_tecnico_o_parcial_es_rechazado_una_vez_sin_ACK_ni_reintento_local(string fallo)
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionSaga.CrearAsync(entorno);
        if (fallo == "excepcion") sesion.Estado.Stock.ErrorDescuento = new IOException("Fallo técnico simulado.");
        else if (fallo == "resultado") sesion.Estado.Stock.RechazoDescuento = Error.Unavailable("Stock.NoDisponible", "Persistencia no disponible.");
        else sesion.Estado.Mensajes.ErrorRegistro = new IOException("Fallo al registrar después de publicar.");
        entorno.Enviar("venta.creada", Creada());
        var rechazo = await entorno.RecibirAsync(sesion.Rechazos);
        EntornoRabbitMqPrueba.VerificarRechazo(rechazo);
        using var cuerpo = JsonDocument.Parse(rechazo.Body);
        Assert.Equal(DoblesProcesamientoVentas.MensajeId, cuerpo.RootElement.GetProperty("mensajeId").GetString());
        Assert.Single(sesion.Estado.Orden, p => p == "descontar");
        Assert.Empty(sesion.Estado.Mensajes.Procesados);
        Assert.Equal(fallo == "registro" ? 8 : 10, sesion.Estado.Stock.Cantidades[3]);
        if (fallo == "registro")
            Assert.Equal("stock.descontado", (await entorno.RecibirAsync(sesion.Observacion)).RoutingKey);
        await VerificarSinAckAsync(entorno);
        await sesion.DetenerAsync();
        entorno.VerificarSinEntregasPendientes();
        Assert.Null(entorno.Sonda.BasicGet(sesion.Rechazos, autoAck: true));
        Assert.Null(entorno.Sonda.BasicGet(sesion.Observacion, autoAck: true));
    }

    [RabbitMqTheory]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("malformado")]
    public async Task GUID_invalido_es_rechazado_por_el_procesador_real_sin_efectos(string id)
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        await using var sesion = await SesionSaga.CrearAsync(entorno);
        entorno.Enviar("venta.creada", Creada() with { MensajeId = id });
        EntornoRabbitMqPrueba.VerificarRechazo(await entorno.RecibirAsync(sesion.Rechazos));
        Assert.Empty(sesion.Estado.Orden);
        Assert.Empty(sesion.Estado.Mensajes.Procesados);
        Assert.Equal(10, sesion.Estado.Stock.Cantidades[3]);
        await VerificarSinAckAsync(entorno);
        await sesion.DetenerAsync();
        entorno.VerificarSinEntregasPendientes();
        Assert.Null(entorno.Sonda.BasicGet(sesion.Observacion, autoAck: true));
    }

    private static async Task VerificarSinAckAsync(EntornoRabbitMqPrueba entorno)
    {
        var cola = await entorno.LeerAsync("queues/%2F/productos.queue");
        if (cola.TryGetProperty("message_stats", out var estadisticas) && estadisticas.TryGetProperty("ack", out var ack))
            Assert.Equal(0, ack.GetInt32());
        // x-death:rejected y el cierre sin redelivery acreditan el rechazo, además del contador.
    }

    private static VentaCreadaEvento Creada() => DoblesProcesamientoVentas.Creada(new(3, 2), new(7, 1));
    private static VentaAnuladaEvento Anulada() => DoblesProcesamientoVentas.Anulada(new(3, 2), new(7, 1));

    private sealed class SesionSaga : IAsyncDisposable
    {
        private readonly ServiceProvider servicios;
        private bool detenido;
        public DoblesProcesamientoVentas Estado { get; } = new();
        public RabbitConsumerProductos Consumidor { get; }
        public string Observacion { get; }
        public string Rechazos { get; }

        private SesionSaga(EntornoRabbitMqPrueba entorno, string rechazos)
        {
            Rechazos = rechazos;
            Observacion = entorno.CrearCola("stock.#");
            var coleccion = new ServiceCollection();
            coleccion.AddSingleton(entorno.Opciones);
            coleccion.AddSingleton(entorno.Conexion);
            // El mismo inventario y conjunto de procesados son visibles en todos los scopes.
            // Solo el consumidor los modifica, secuencialmente; se leen después de su ACK real.
            coleccion.AddScoped<IStockRepository>(_ => Estado.Stock);
            coleccion.AddScoped<IMensajesProcesadosRepository>(_ => Estado.Mensajes);
            coleccion.AddProductosMensajeria(new ConfigurationBuilder().Build());
            servicios = coleccion.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            using (var scope = servicios.CreateScope())
            {
                Assert.IsType<ProcesarVentaCreada>(scope.ServiceProvider.GetRequiredService<IProcesarVentaCreada>());
                Assert.IsType<ProcesarVentaAnulada>(scope.ServiceProvider.GetRequiredService<IProcesarVentaAnulada>());
            }
            Assert.Same(servicios.GetRequiredService<RabbitPublisher>(), servicios.GetRequiredService<IEventPublisher>());
            Consumidor = Assert.IsType<RabbitConsumerProductos>(Assert.Single(servicios.GetServices<IHostedService>()));
        }

        public static async Task<SesionSaga> CrearAsync(EntornoRabbitMqPrueba entorno)
        {
            var sesion = new SesionSaga(entorno, await entorno.PrepararConsumidorAsync());
            try
            {
                await sesion.Consumidor.StartAsync(entorno.Ct);
                await entorno.EsperarSuscripcionAsync();
                return sesion;
            }
            catch { await sesion.DisposeAsync(); throw; }
        }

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
