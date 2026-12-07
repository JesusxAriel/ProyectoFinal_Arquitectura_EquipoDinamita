using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Productos.Adapters.In.Messaging;
using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Domain;
using PuntoMarket.Productos.Tests.UseCases;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Xunit;
using Dobles = PuntoMarket.Productos.Tests.Messaging.ConexionRabbitMqTests.InterfazSimulada;

namespace PuntoMarket.Productos.Tests.Messaging;

public sealed class RabbitConsumerProductosTests
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static string EventoJson(string ruta = "venta.creada") => JsonSerializer.Serialize(
        ruta == "venta.creada" ? (object)DoblesProcesamientoVentas.Creada(new(3, 2), new(7, 1)) :
        DoblesProcesamientoVentas.Anulada(new(3, 2), new(7, 1)), Json);

    [Fact]
    public async Task Declara_topologia_durable_bindings_prefetch_y_confirmacion_manual()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        await escenario.IniciarAsync(canal);
        VerificarTopologia(canal);
        Assert.IsType<EventingBasicConsumer>(canal.Consumidor);
        Assert.False(new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion()).CrearFabrica().DispatchConsumersAsync);
    }

    [Theory]
    [InlineData("venta.creada")]
    [InlineData("venta.anulada")]
    public async Task Deserializa_y_delega_campos_contractuales_con_scope_liberado_antes_del_ACK(string ruta)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        await escenario.IniciarAsync(canal);
        canal.Entregar(ruta, EventoJson(ruta));
        var decision = await canal.DecidirAsync();
        Assert.True(decision.Ack);
        Assert.Equal(1UL, decision.Etiqueta);
        Assert.Equal(1, decision.AlcancesLiberados);
        var llamada = Assert.Single(escenario.Estado.Invocaciones);
        Assert.Equal(EventoJson(ruta), JsonSerializer.Serialize(llamada.Evento, Json));
        if (ruta == "venta.creada") Assert.IsType<VentaCreadaEvento>(llamada.Evento);
        else Assert.IsType<VentaAnuladaEvento>(llamada.Evento);
        Assert.True(Assert.Single(escenario.Estado.Tokens).CanBeCanceled);
    }

    [Fact]
    public async Task Cada_entrega_tiene_scope_y_se_procesa_secuencialmente_copiando_el_cuerpo()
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
            return Result.Success();
        };
        await escenario.IniciarAsync(canal);
        canal.Entregar("venta.creada", EventoJson());
        await inicio.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var cuerpo = Encoding.UTF8.GetBytes(EventoJson("venta.anulada"));
        canal.Consumidor!.HandleBasicDeliver("productos-tag", 2, false, "saga.exchange", "venta.anulada", null!, cuerpo);
        Array.Fill(cuerpo, (byte)'!'); // El buffer del cliente deja de ser válido al salir del callback.
        Assert.Equal(1, escenario.Estado.Creados);
        Assert.Empty(canal.DecisionesObservadas);
        continuar.TrySetResult();
        Assert.True((await canal.DecidirAsync()).Ack);
        var segunda = await canal.DecidirAsync();
        Assert.True(segunda.Ack);
        Assert.Equal(2UL, segunda.Etiqueta);
        Assert.Equal(2, segunda.AlcancesLiberados);
        Assert.Equal(2, escenario.Estado.Invocaciones.Select(i => i.Alcance).Distinct().Count());
        Assert.Equal(EventoJson("venta.anulada"), JsonSerializer.Serialize(escenario.Estado.Invocaciones.Last().Evento, Json));
    }

    [Theory]
    [InlineData("desconocida", "{}")]
    [InlineData("Venta.Creada", "{}")]
    [InlineData("venta.creada", "{")]
    [InlineData("venta.creada", "null")]
    [InlineData("venta.anulada", "null")]
    [InlineData("venta.creada", "[]")]
    [InlineData("venta.creada", "123")]
    [InlineData("venta.creada", "{\"mensajeId\":123}")]
    [InlineData("venta.anulada", "{\"lineas\":{}}")]
    public async Task Entregas_no_deserializables_se_rechazan_sin_scope_ni_requeue(string ruta, string json)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        await escenario.IniciarAsync(canal);
        canal.Entregar(ruta, json);
        Rechazado(await canal.DecidirAsync());
        Assert.Empty(escenario.Estado.Invocaciones);
        Assert.Equal(0, escenario.Estado.Creados);
    }

    public static IEnumerable<object[]> EventosInvalidos() => DoblesProcesamientoVentas.CasosInvalidos();

    [Theory]
    [MemberData(nameof(EventosInvalidos))]
    public async Task Datos_invalidos_se_delegan_a_la_validacion_real_y_no_producen_efectos(string caso)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var aplicacion = UsarAplicacion(escenario);
        await escenario.IniciarAsync(canal);
        canal.Entregar("venta.creada", JsonSerializer.Serialize(DoblesProcesamientoVentas.CreadaInvalida(caso), Json));
        Rechazado(await canal.DecidirAsync());
        Assert.Empty(aplicacion.Orden);
        Assert.Empty(aplicacion.Publicador.Intentos);
        Assert.Empty(aplicacion.Mensajes.Procesados);
        Assert.Equal(10, aplicacion.Stock.Cantidades[3]);
        Assert.Equal(caso == "nulo" ? 0 : 1, escenario.Estado.Liberados);
        if (caso != "nulo") Assert.Contains(escenario.Logger.Mensajes, m => m.Contains("contractuales inválidos", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public async Task Anulacion_sin_motivo_se_rechaza_sin_restaurar(string? motivo)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var aplicacion = UsarAplicacion(escenario);
        await escenario.IniciarAsync(canal);
        canal.Entregar("venta.anulada", JsonSerializer.Serialize(DoblesProcesamientoVentas.Anulada() with { Motivo = motivo! }, Json));
        Rechazado(await canal.DecidirAsync());
        Assert.Empty(aplicacion.Orden);
        Assert.Equal(10, aplicacion.Stock.Cantidades[3]);
    }

    [Theory]
    [InlineData("venta.creada")]
    [InlineData("venta.anulada")]
    public async Task Procesador_real_confirma_el_exito_y_el_duplicado_sin_repetir_efectos(string ruta)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var aplicacion = UsarAplicacion(escenario);
        await escenario.IniciarAsync(canal);
        canal.Entregar(ruta, EventoJson(ruta));
        Assert.True((await canal.DecidirAsync()).Ack);
        var stock = aplicacion.Stock.Cantidades[3];
        Assert.Equal(ruta == "venta.creada" ? 8 : 12, stock);
        Assert.Contains(DoblesProcesamientoVentas.MensajeId, aplicacion.Mensajes.Procesados);
        canal.Entregar(ruta, EventoJson(ruta), 2);
        Assert.True((await canal.DecidirAsync()).Ack);
        Assert.Equal(stock, aplicacion.Stock.Cantidades[3]);
        Assert.Single(aplicacion.Orden, p => p == (ruta == "venta.creada" ? "descontar" : "restaurar"));
        Assert.Equal(ruta == "venta.creada" ? 1 : 0, aplicacion.Publicador.Publicaciones.Count);
    }

    [Fact]
    public async Task Rechazo_de_stock_publicado_por_Application_es_exito_y_recibe_ACK()
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var aplicacion = UsarAplicacion(escenario);
        aplicacion.Stock.Cantidades[3] = 0;
        await escenario.IniciarAsync(canal);
        canal.Entregar("venta.creada", EventoJson());
        Assert.True((await canal.DecidirAsync()).Ack);
        var publicacion = Assert.Single(aplicacion.Publicador.Publicaciones);
        Assert.Equal("stock.fallido", publicacion.RoutingKey);
        Assert.IsType<StockFallidoEvento>(publicacion.Evento);
        Assert.Contains(DoblesProcesamientoVentas.MensajeId, aplicacion.Mensajes.Procesados);
        Assert.Equal(0, aplicacion.Stock.Cantidades[3]);
        Assert.Equal(5, aplicacion.Stock.Cantidades[7]);
    }

    [Theory]
    [InlineData(ErrorType.Unavailable)]
    [InlineData(ErrorType.Conflict)]
    [InlineData(ErrorType.NotFound)]
    [InlineData(ErrorType.Unauthorized)]
    [InlineData(ErrorType.Validation)]
    public async Task Result_fallido_no_se_confirma_ni_reintenta_aunque_su_texto_imite_la_validacion(ErrorType tipo)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        escenario.Estado.Accion = (_, _) => Task.FromResult(Result.Failure(new Error("Dependencia.Fallo", "Evento.VentaCreadaInvalida Password=secreto-simulado", tipo)));
        await escenario.IniciarAsync(canal);
        canal.Entregar("venta.creada", EventoJson());
        var decision = await canal.DecidirAsync();
        Rechazado(decision);
        Assert.Equal(1, decision.AlcancesLiberados);
        Assert.Single(escenario.Estado.Invocaciones);
        Assert.DoesNotContain(escenario.Logger.Mensajes, m => m.Contains("secreto-simulado", StringComparison.Ordinal) || m.Contains("contractuales inválidos", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("timeout")]
    [InlineData("io")]
    [InlineData("cancelacion_ajena")]
    [InlineData("permanente")]
    public async Task Excepciones_no_reintentan_el_procesamiento_ni_exponen_su_mensaje(string tipo)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario((_, _) => throw new InvalidOperationException("No debe pausar ni reintentar."), canal);
        escenario.Estado.Accion = (_, _) => throw tipo switch
        {
            "timeout" => new TimeoutException("Password=secreto-simulado"),
            "io" => new IOException("Password=secreto-simulado"),
            "cancelacion_ajena" => new OperationCanceledException("Password=secreto-simulado"),
            _ => new InvalidOperationException("Password=secreto-simulado")
        };
        await escenario.IniciarAsync(canal);
        canal.Entregar("venta.creada", EventoJson());
        Rechazado(await canal.DecidirAsync());
        Assert.Single(escenario.Estado.Invocaciones);
        Assert.Equal(1, escenario.Estado.Liberados);
        Assert.DoesNotContain(escenario.Logger.Mensajes, m => m.Contains("secreto-simulado", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("publicar", "venta.creada", 8)]
    [InlineData("marcar", "venta.creada", 8)]
    [InlineData("marcar", "venta.anulada", 12)]
    public async Task Fallo_parcial_real_se_rechaza_sin_repetir_el_efecto_de_stock(string fallo, string ruta, int stockEsperado)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var aplicacion = UsarAplicacion(escenario);
        if (fallo == "publicar") aplicacion.Publicador.ErrorPublicacion = new IOException();
        else aplicacion.Mensajes.ErrorRegistro = new IOException();
        await escenario.IniciarAsync(canal);
        canal.Entregar(ruta, EventoJson(ruta));
        Rechazado(await canal.DecidirAsync());
        Assert.Single(escenario.Estado.Invocaciones);
        Assert.Equal(stockEsperado, aplicacion.Stock.Cantidades[3]);
        Assert.Single(aplicacion.Orden, p => p == (ruta == "venta.creada" ? "descontar" : "restaurar"));
        Assert.Empty(aplicacion.Mensajes.Procesados);
        Assert.Equal(ruta == "venta.creada" && fallo == "marcar" ? 1 : 0, aplicacion.Publicador.Publicaciones.Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cancelar_durante_procesamiento_no_confirma_aunque_el_procesador_devuelva_exito(bool devuelveExito)
    {
        var canal = new CanalSimulado();
        await using var escenario = new Escenario(canal);
        var inicio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        escenario.Estado.Accion = async (_, ct) =>
        {
            inicio.TrySetResult();
            try { await Task.Delay(Timeout.InfiniteTimeSpan, ct); }
            catch (OperationCanceledException) when (devuelveExito) { }
            return Result.Success();
        };
        await escenario.IniciarAsync(canal);
        canal.Entregar("venta.creada", EventoJson());
        await inicio.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await escenario.DetenerAsync();
        Assert.Empty(canal.DecisionesObservadas);
        Assert.True(Assert.Single(escenario.Estado.Tokens).IsCancellationRequested);
        Assert.Equal(1, escenario.Estado.Liberados);
        VerificarCierre(canal, 1);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Recupera_la_suscripcion_tras_cierre_o_cancelacion_del_broker(bool cancelacion)
    {
        var primero = new CanalSimulado();
        var segundo = new CanalSimulado();
        var pausas = new List<TimeSpan>();
        await using var escenario = new Escenario((tiempo, _) => { pausas.Add(tiempo); return Task.CompletedTask; }, primero, segundo);
        await escenario.IniciarAsync(primero);
        if (cancelacion) primero.CancelarDesdeBroker(); else primero.CerrarDesdeBroker();
        await segundo.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));
        segundo.Entregar("venta.anulada", EventoJson("venta.anulada"));
        Assert.True((await segundo.DecidirAsync()).Ack);
        Assert.Equal(2, escenario.Aperturas);
        Assert.Equal(TimeSpan.FromSeconds(3), Assert.Single(pausas));
        VerificarTopologia(segundo);
        VerificarCierre(primero, cancelacion ? 1 : 0);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Fallo_de_ACK_o_NACK_recupera_canal_sin_repetir_localmente_el_procesador(bool nack)
    {
        var primero = new CanalSimulado { EtapaConError = nack ? "BasicNack" : "BasicAck" };
        var segundo = new CanalSimulado();
        await using var escenario = new Escenario((_, _) => Task.CompletedTask, primero, segundo);
        if (nack) escenario.Estado.Accion = (_, _) => Task.FromResult(Result.Failure(Error.Unavailable("Infra.Fallo", "No disponible.")));
        await escenario.IniciarAsync(primero);
        primero.Entregar("venta.creada", EventoJson());
        await segundo.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(escenario.Estado.Invocaciones);
        Assert.Empty(primero.DecisionesObservadas);
        Assert.Equal(1, escenario.Estado.Liberados);
        Assert.Single(primero.Llamadas, l => l.Nombre == (nack ? "BasicNack" : "BasicAck"));
        VerificarCierre(primero, 1);
    }

    [Fact]
    public async Task Canal_cerrado_durante_el_caso_no_confirma_y_recupera_sin_repetir_la_operacion()
    {
        var primero = new CanalSimulado();
        var segundo = new CanalSimulado();
        await using var escenario = new Escenario((_, _) => Task.CompletedTask, primero, segundo);
        var inicio = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var continuar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        escenario.Estado.Accion = async (_, ct) =>
        {
            inicio.TrySetResult();
            await continuar.Task.WaitAsync(ct);
            return Result.Success();
        };
        await escenario.IniciarAsync(primero);
        primero.Entregar("venta.creada", EventoJson());
        await inicio.Task.WaitAsync(TimeSpan.FromSeconds(5));
        primero.CerrarDesdeBroker();
        continuar.TrySetResult();
        await segundo.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.Single(escenario.Estado.Invocaciones);
        Assert.Empty(primero.DecisionesObservadas);
        Assert.Equal(1, escenario.Estado.Liberados);
        VerificarCierre(primero, 0);
    }

    [Theory]
    [InlineData("ExchangeDeclare")]
    [InlineData("QueueDeclare")]
    [InlineData("QueueBind")]
    [InlineData("BasicQos")]
    [InlineData("BasicConsume")]
    public async Task Fallo_al_suscribir_libera_canal_y_reintenta_solo_la_suscripcion(string etapa)
    {
        var primero = new CanalSimulado { EtapaConError = etapa };
        var segundo = new CanalSimulado();
        await using var escenario = new Escenario((_, _) => Task.CompletedTask, primero, segundo);
        await escenario.IniciarAsync(segundo);
        VerificarCierre(primero, 0);
        Assert.Equal(2, escenario.Aperturas);
        Assert.Empty(escenario.Estado.Invocaciones);
    }

    [Fact]
    public async Task Recuperacion_agota_cinco_intentos_con_cuatro_esperas_y_expone_el_fallo()
    {
        var pausas = new List<TimeSpan>();
        await using var escenario = new Escenario((tiempo, ct) =>
        {
            Assert.True(ct.CanBeCanceled);
            pausas.Add(tiempo);
            return Task.CompletedTask;
        });
        escenario.AbrirAlternativo = _ => throw new IOException("Password=secreto-simulado");
        await escenario.Consumidor.StartAsync(default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => escenario.Consumidor.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal(5, escenario.Aperturas);
        Assert.Equal(4, pausas.Count);
        Assert.All(pausas, p => Assert.Equal(TimeSpan.FromSeconds(3), p));
        Assert.DoesNotContain(escenario.Logger.Mensajes, m => m.Contains("secreto-simulado", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Detener_cancela_espera_de_recuperacion_sin_nuevas_aperturas()
    {
        var pausa = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var escenario = new Escenario((_, ct) => { pausa.TrySetResult(); return Task.Delay(Timeout.InfiniteTimeSpan, ct); });
        escenario.AbrirAlternativo = _ => throw new IOException();
        await escenario.Consumidor.StartAsync(default);
        await pausa.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await escenario.DetenerAsync();
        Assert.Equal(1, escenario.Aperturas);
    }

    [Fact]
    public async Task Constructor_publico_usa_la_conexion_compartida_sin_liberarla_al_detener()
    {
        var canal = new CanalSimulado();
        var liberaciones = 0;
        var conexionSimulada = Dobles.Crear<IConnection>((metodo, _) => metodo.Name switch
        {
            "get_IsOpen" => true,
            "CreateModel" => canal.Modelo,
            "Dispose" => Liberar(),
            "Abort" => null,
            _ => throw new NotSupportedException(metodo.Name)
        });
        var opciones = new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion());
        using var conexion = new ConexionRabbitMq(opciones, () => conexionSimulada, (_, _) => { }, NullLogger<ConexionRabbitMq>.Instance);
        await using var servicios = new ServiceCollection().BuildServiceProvider();
        using var consumidor = new RabbitConsumerProductos(conexion, opciones, servicios.GetRequiredService<IServiceScopeFactory>(), NullLogger<RabbitConsumerProductos>.Instance);
        await consumidor.StartAsync(default);
        await canal.Suscrito.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await consumidor.StopAsync(limite.Token);
        Assert.Equal(0, liberaciones);
        VerificarCierre(canal, 1);
        object? Liberar() { liberaciones++; return null; }
    }

    private static void Rechazado(Decision decision)
    {
        Assert.False(decision.Ack);
        Assert.False(decision.Requeue);
    }

    private static DoblesProcesamientoVentas UsarAplicacion(Escenario escenario)
    {
        var aplicacion = new DoblesProcesamientoVentas();
        escenario.Estado.Accion = (evento, ct) => evento switch
        {
            VentaCreadaEvento creada => aplicacion.CrearProcesador().EjecutarAsync(creada, ct),
            VentaAnuladaEvento anulada => aplicacion.AnularProcesador().EjecutarAsync(anulada, ct),
            _ => throw new InvalidOperationException()
        };
        return aplicacion;
    }

    private static void VerificarTopologia(CanalSimulado canal)
    {
        var exchange = Assert.Single(canal.Llamadas, l => l.Nombre == "ExchangeDeclare").Argumentos;
        Assert.Equal(new object?[] { "saga.exchange", ExchangeType.Topic, true, false, null }, exchange);
        var cola = Assert.Single(canal.Llamadas, l => l.Nombre == "QueueDeclare").Argumentos;
        Assert.Equal(new object?[] { "productos.queue", true, false, false, null }, cola);
        var bindings = canal.Llamadas.Where(l => l.Nombre == "QueueBind").ToArray();
        Assert.Equal(2, bindings.Length);
        Assert.Equal(new object?[] { "productos.queue", "saga.exchange", "venta.creada", null }, bindings[0].Argumentos);
        Assert.Equal(new object?[] { "productos.queue", "saga.exchange", "venta.anulada", null }, bindings[1].Argumentos);
        Assert.Equal(new object?[] { 0U, (ushort)1, false }, Assert.Single(canal.Llamadas, l => l.Nombre == "BasicQos").Argumentos);
        var consumir = Assert.Single(canal.Llamadas, l => l.Nombre == "BasicConsume").Argumentos;
        Assert.Equal("productos.queue", consumir[0]);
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
        public ConcurrentQueue<CancellationToken> Tokens { get; } = new();
        public ConcurrentQueue<(object Evento, int Alcance)> Invocaciones { get; } = new();
        public Func<object, CancellationToken, Task<Result>> Accion { get; set; } = (_, _) => Task.FromResult(Result.Success());
    }

    private sealed class CasosDePrueba : IProcesarVentaCreada, IProcesarVentaAnulada, IAsyncDisposable
    {
        private readonly EstadoDePrueba estado;
        private readonly int alcance;
        public CasosDePrueba(EstadoDePrueba estado) { this.estado = estado; alcance = Interlocked.Increment(ref estado.Creados); }
        public Task<Result> EjecutarAsync(VentaCreadaEvento evento, CancellationToken ct) => Ejecutar(evento, ct);
        public Task<Result> EjecutarAsync(VentaAnuladaEvento evento, CancellationToken ct) => Ejecutar(evento, ct);
        private Task<Result> Ejecutar(object evento, CancellationToken ct)
        {
            estado.Invocaciones.Enqueue((evento, alcance));
            estado.Tokens.Enqueue(ct);
            return estado.Accion(evento, ct);
        }
        public ValueTask DisposeAsync() { Interlocked.Increment(ref estado.Liberados); return ValueTask.CompletedTask; }
    }

    private sealed class Escenario : IAsyncDisposable
    {
        public EstadoDePrueba Estado { get; } = new();
        public LoggerDePrueba Logger { get; } = new();
        public ServiceProvider Proveedor { get; }
        public RabbitConsumerProductos Consumidor { get; }
        public int Aperturas;
        public Func<CancellationToken, IModel>? AbrirAlternativo { get; set; }
        public Escenario(params CanalSimulado[] canales) : this(Task.Delay, canales) { }
        public Escenario(Func<TimeSpan, CancellationToken, Task> esperar, params CanalSimulado[] canales)
        {
            var servicios = new ServiceCollection();
            servicios.AddScoped<IProcesarVentaCreada>(_ => new CasosDePrueba(Estado));
            servicios.AddScoped<IProcesarVentaAnulada>(_ => new CasosDePrueba(Estado));
            Proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
            var disponibles = new ConcurrentQueue<CanalSimulado>(canales);
            Consumidor = new RabbitConsumerProductos(ct =>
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

    private sealed class LoggerDePrueba : ILogger<RabbitConsumerProductos>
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
                    case "QueueDeclare": return new QueueDeclareOk("productos.queue", 0, 0);
                    case "BasicConsume":
                        Consumidor = (IBasicConsumer)args[6]!;
                        Consumidor.HandleBasicConsumeOk("productos-tag");
                        Suscrito.TrySetResult();
                        return "productos-tag";
                    case "BasicAck":
                        if (!Abierto) throw new IOException("El canal simulado está cerrado.");
                        Assert.Equal(false, args[1]);
                        Decidir(new Decision(true, (ulong)args[0]!, false, AlcancesLiberados()));
                        return null;
                    case "BasicNack":
                        if (!Abierto) throw new IOException("El canal simulado está cerrado.");
                        Assert.Equal(false, args[1]);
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
            Consumidor!.HandleBasicDeliver("productos-tag", etiqueta, false, "saga.exchange", routingKey, null!, Encoding.UTF8.GetBytes(json));
        public void CerrarDesdeBroker()
        {
            Abierto = false;
            cierre?.Invoke(Modelo, new ShutdownEventArgs(ShutdownInitiator.Peer, 320, "Cierre simulado."));
        }
        public void CancelarDesdeBroker() => Consumidor!.HandleBasicCancel("productos-tag");
    }
}
