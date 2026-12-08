using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using PuntoMarket.Ventas.Infrastructure.Outbox;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using Xunit;
using Dobles = PuntoMarket.Ventas.Tests.Messaging.ConexionRabbitMqTests.InterfazSimulada;

namespace PuntoMarket.Ventas.Tests.Messaging;

public sealed class VentasOutboxCompatibilityTests
{
    private const string MensajeId = "c9aa85db-c460-4616-bf45-5af6b4795431";

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Composicion_real_resuelve_singletons_sin_ciclos_y_conserva_orden_sin_duplicados(bool repetir)
    {
        var configuracion = Configuracion();
        var servicios = new ServiceCollection();
        servicios.AddSingleton<IConfiguration>(configuracion);
        servicios.AddVentasInfrastructure(configuracion);
        servicios.AddVentasMensajeria(configuracion);
        servicios.AddVentasOutbox();
        var decorador = Assert.Single(servicios, s => s.ServiceType == typeof(IEventPublisher));
        var cantidad = servicios.Count;

        if (repetir)
        {
            for (var i = 0; i < 2; i++)
            {
                servicios.AddVentasMensajeria(configuracion);
                Assert.Same(decorador, Assert.Single(servicios, s => s.ServiceType == typeof(IEventPublisher)));
                servicios.AddVentasOutbox();
                servicios.AddVentasInfrastructure(configuracion);
            }
        }

        Assert.Equal(cantidad, servicios.Count);
        foreach (var tipo in new[]
        {
            typeof(RabbitMqOpciones), typeof(ConexionRabbitMq), typeof(RabbitPublisher),
            typeof(IEventPublisher), typeof(OutboxEventPublisher), typeof(IOutboxRepository),
            typeof(OutboxDispatcher), typeof(ConexionMySql)
        })
            Assert.Equal(ServiceLifetime.Singleton, Assert.Single(servicios, s => s.ServiceType == tipo).Lifetime);
        foreach (var tipo in new[] { typeof(IBitacoraSagaRepository), typeof(IMensajesProcesadosRepository) })
            Assert.Equal(ServiceLifetime.Scoped, Assert.Single(servicios, s => s.ServiceType == tipo).Lifetime);

        using var proveedor = CrearProveedor(servicios);
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        Assert.IsType<OutboxEventPublisher>(proveedor.GetRequiredService<IEventPublisher>());
        Assert.Same(proveedor.GetRequiredService<OutboxEventPublisher>(), proveedor.GetRequiredService<IEventPublisher>());
        Assert.IsType<RabbitPublisher>(proveedor.GetRequiredService<RabbitPublisher>());
        Assert.IsType<OutboxMySqlRepository>(proveedor.GetRequiredService<IOutboxRepository>());
        foreach (var tipo in new[]
        {
            typeof(IEventPublisher), typeof(RabbitPublisher), typeof(OutboxDispatcher),
            typeof(IOutboxRepository), typeof(ConexionRabbitMq), typeof(RabbitMqOpciones)
        })
        {
            Assert.Same(proveedor.GetRequiredService(tipo), primero.ServiceProvider.GetRequiredService(tipo));
            Assert.Same(proveedor.GetRequiredService(tipo), segundo.ServiceProvider.GetRequiredService(tipo));
        }
        foreach (var tipo in new[] { typeof(IBitacoraSagaRepository), typeof(IMensajesProcesadosRepository) })
        {
            Assert.Same(primero.ServiceProvider.GetRequiredService(tipo), primero.ServiceProvider.GetRequiredService(tipo));
            Assert.NotSame(primero.ServiceProvider.GetRequiredService(tipo), segundo.ServiceProvider.GetRequiredService(tipo));
            Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService(tipo));
        }

        var hospedados = proveedor.GetServices<IHostedService>().ToArray();
        Assert.Equal(3, hospedados.Length);
        Assert.IsType<VentasDatabaseInitializer>(hospedados[0]);
        Assert.Null(Assert.IsType<RabbitConsumerVentas>(hospedados[1]).ExecuteTask);
        Assert.Same(proveedor.GetRequiredService<OutboxDispatcher>(), hospedados[2]);
        Assert.Null(proveedor.GetRequiredService<OutboxDispatcher>().ExecuteTask);
        Assert.All(servicios.Where(s => s.ServiceType == typeof(IHostedService)),
            s => Assert.Equal(ServiceLifetime.Singleton, s.Lifetime));
    }

    [Fact]
    public void Composicion_no_abre_conexiones_ni_resuelve_casos_scoped_desde_la_raiz()
    {
        using var entorno = new Entorno();
        entorno.Servicios.AddScoped<IProcesarStockDescontado>(_ =>
            throw new Xunit.Sdk.XunitException("No debe resolver el caso de stock al componer los servicios."));
        entorno.Servicios.AddScoped<IProcesarStockFallido>(_ =>
            throw new Xunit.Sdk.XunitException("No debe resolver el caso de stock al componer los servicios."));
        using var proveedor = CrearProveedor(entorno.Servicios);

        Assert.IsType<OutboxEventPublisher>(proveedor.GetRequiredService<IEventPublisher>());
        Assert.IsType<RabbitPublisher>(proveedor.GetRequiredService<RabbitPublisher>());
        Assert.IsType<OutboxDispatcher>(proveedor.GetRequiredService<OutboxDispatcher>());
        Assert.Equal(2, proveedor.GetServices<IHostedService>().Count());
        Assert.Equal(0, entorno.Aperturas);
        Assert.Empty(entorno.Canales);
        Assert.Empty(entorno.Repositorio.Mensajes);
    }

    [Fact]
    public void Outbox_sin_publicador_previo_falla_explicitamente_sin_registros_parciales()
    {
        var servicios = new ServiceCollection();

        var error = Assert.Throws<InvalidOperationException>(() => servicios.AddVentasOutbox());

        Assert.Contains("Registre exactamente un publicador real", error.Message);
        Assert.Empty(servicios);
    }

    [Theory]
    [InlineData("venta.creada")]
    [InlineData("venta.confirmada")]
    [InlineData("venta.anulada")]
    public async Task Flujo_real_conserva_el_contrato_y_publica_un_objeto_JSON_persistente(string routingKey)
    {
        using var entorno = new Entorno();
        using var proveedor = CrearProveedor(entorno.Servicios);
        var (evento, esperado) = Evento(routingKey);

        await proveedor.GetRequiredService<IEventPublisher>().PublicarAsync(routingKey, evento);

        var fila = Assert.Single(entorno.Repositorio.Mensajes);
        Assert.Equal(MensajeId, fila.MensajeId);
        Assert.Equal(routingKey, fila.RoutingKey);
        VerificarJson(esperado, fila.Payload);
        Assert.Empty(entorno.Canales);
        Assert.Equal(0, entorno.Aperturas);
        Assert.Empty(entorno.Repositorio.Confirmados);

        await proveedor.GetRequiredService<OutboxDispatcher>().ProcesarPendientesAsync();

        var canal = Assert.Single(entorno.Canales);
        Assert.Equal(1, entorno.Aperturas);
        Assert.Equal(1, canal.Publicaciones);
        Assert.Equal("saga.exchange", canal.Exchange);
        Assert.Equal(routingKey, canal.RoutingKey);
        Assert.True(canal.Mandatory);
        Assert.Equal("application/json", canal.Propiedades.ContentType);
        Assert.Equal("utf-8", canal.Propiedades.ContentEncoding);
        Assert.Equal(2, canal.Propiedades.DeliveryMode);
        Assert.Equal(fila.MensajeId, canal.Propiedades.MessageId);
        VerificarJson(esperado, System.Text.Encoding.UTF8.GetString(canal.Cuerpo));
        Assert.Equal(fila.Id, Assert.Single(entorno.Repositorio.Confirmados));
        Assert.Single(entorno.Repositorio.Mensajes);
        Assert.Equal(new[] { "publicar", "ack", "confirmado" }, entorno.Pasos);
        Assert.Equal(1, canal.Liberaciones);
        Assert.Equal(0, canal.Suscripciones);
    }

    [Theory]
    [InlineData("venta.creada")]
    [InlineData("venta.confirmada")]
    [InlineData("venta.anulada")]
    public async Task Dispatcher_espera_el_ACK_antes_de_confirmar_la_fila(string routingKey)
    {
        using var entorno = new Entorno { Responder = _ => { } };
        using var proveedor = CrearProveedor(entorno.Servicios);
        await proveedor.GetRequiredService<IEventPublisher>().PublicarAsync(routingKey, Evento(routingKey).Evento);

        var pendiente = proveedor.GetRequiredService<OutboxDispatcher>().ProcesarPendientesAsync();
        var canal = Assert.Single(entorno.Canales);
        try
        {
            Assert.False(pendiente.IsCompleted);
            Assert.Empty(entorno.Repositorio.Confirmados);
            Assert.Equal(0, entorno.Repositorio.Fallos);
            Assert.Equal(new[] { "publicar" }, entorno.Pasos);
        }
        finally
        {
            canal.Confirmar();
            await pendiente;
        }

        Assert.Equal(1L, Assert.Single(entorno.Repositorio.Confirmados));
        Assert.Equal(new[] { "publicar", "ack", "confirmado" }, entorno.Pasos);
    }

    [Theory]
    [InlineData("venta.creada", "nack")]
    [InlineData("venta.creada", "return")]
    [InlineData("venta.creada", "timeout")]
    [InlineData("venta.confirmada", "nack")]
    [InlineData("venta.confirmada", "return")]
    [InlineData("venta.confirmada", "timeout")]
    [InlineData("venta.anulada", "nack")]
    [InlineData("venta.anulada", "return")]
    [InlineData("venta.anulada", "timeout")]
    public async Task Fallo_no_confirma_y_el_nuevo_despacho_conserva_el_identificador(string routingKey, string fallo)
    {
        using var entorno = new Entorno
        {
            Responder = canal =>
            {
                if (fallo == "nack") canal.Rechazar();
                if (fallo == "return") { canal.Devolver(); canal.Confirmar(); }
            }
        };
        var reloj = new RelojManual();
        entorno.Servicios.AddSingleton<TimeProvider>(reloj);
        using var proveedor = CrearProveedor(entorno.Servicios);
        var publicador = proveedor.GetRequiredService<IEventPublisher>();
        var dispatcher = proveedor.GetRequiredService<OutboxDispatcher>();
        var (evento, esperado) = Evento(routingKey);
        await publicador.PublicarAsync(routingKey, evento);
        var original = Assert.Single(entorno.Repositorio.Mensajes);

        await dispatcher.ProcesarPendientesAsync();

        Assert.Empty(entorno.Repositorio.Confirmados);
        Assert.Equal(1, entorno.Repositorio.Fallos);
        Assert.DoesNotContain("confirmado", entorno.Pasos);
        var primero = Assert.Single(entorno.Canales);
        Assert.Equal(1, primero.Publicaciones);
        Assert.Equal(1, primero.Liberaciones);
        Assert.Equal(0, primero.Suscripciones);
        Assert.Equal(MensajeId, primero.Propiedades.MessageId);
        Assert.Equal(1, Assert.Single(entorno.Repositorio.Mensajes).Intentos);
        entorno.Responder = canal => canal.Confirmar();
        reloj.Avanzar(OutboxDispatcher.EsperaTras(1));

        await dispatcher.ProcesarPendientesAsync();

        Assert.Equal(2, entorno.Canales.Count);
        Assert.Equal(1, entorno.Aperturas);
        Assert.Equal(original.Id, Assert.Single(entorno.Repositorio.Confirmados));
        var conservado = Assert.Single(entorno.Repositorio.Mensajes);
        Assert.Equal(original.MensajeId, conservado.MensajeId);
        Assert.Equal(original.Payload, conservado.Payload);
        Assert.Equal(original.RoutingKey, conservado.RoutingKey);
        Assert.All(entorno.Canales, canal =>
        {
            Assert.Equal(original.MensajeId, canal.Propiedades.MessageId);
            Assert.Equal(original.RoutingKey, canal.RoutingKey);
            VerificarJson(esperado, System.Text.Encoding.UTF8.GetString(canal.Cuerpo));
            Assert.Equal(1, canal.Liberaciones);
            Assert.Equal(0, canal.Suscripciones);
        });
        Assert.Equal(new[] { "publicar", "ack", "confirmado" }, entorno.Pasos.TakeLast(3));
    }

    private static ServiceProvider CrearProveedor(IServiceCollection servicios) =>
        servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private static IConfiguration Configuracion() => new ConfigurationBuilder().AddInMemoryCollection(
        new Dictionary<string, string?>
        {
            ["RabbitMQ:Host"] = "sin-red.invalid",
            ["RabbitMQ:User"] = "usuario-simulado",
            ["RabbitMQ:Password"] = "valor-simulado",
            ["RabbitMQ:Exchange"] = "saga.exchange",
            ["ConnectionStrings:MySqlConnection"] = "Server=sin-red.invalid;Database=ventas_test_composicion;"
        }).Build();

    private static (object Evento, string Json) Evento(string routingKey) => routingKey switch
    {
        "venta.creada" => (new VentaCreadaEvento(MensajeId, 12, "caja.ñ",
            [new LineaEvento(3, 2), new LineaEvento(7, 1)]),
            $$"""{"mensajeId":"{{MensajeId}}","ventaId":12,"usuario":"caja.ñ","lineas":[{"productoId":3,"cantidad":2},{"productoId":7,"cantidad":1}]}"""),
        "venta.confirmada" => (new VentaConfirmadaEvento(MensajeId, 12, "caja.ñ", "V-20261208-0012",
            new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc), new ClienteEvento(4, "1234567", "Juan Pérez"),
            [new LineaConfirmadaEvento(3, "Café 1 kg", 2, 9.50m, 19.00m),
             new LineaConfirmadaEvento(7, "Azúcar", 1, 3.25m, 3.25m)], 22.25m, 0.95m, 21.30m),
            $$"""{"mensajeId":"{{MensajeId}}","ventaId":12,"usuario":"caja.ñ","nroComprobante":"V-20261208-0012","fecha":"2026-12-08T10:30:00Z","cliente":{"id":4,"nitCi":"1234567","razonSocial":"Juan Pérez"},"lineas":[{"productoId":3,"descripcion":"Café 1 kg","cantidad":2,"precioUnitario":9.50,"subtotal":19.00},{"productoId":7,"descripcion":"Azúcar","cantidad":1,"precioUnitario":3.25,"subtotal":3.25}],"subtotal":22.25,"descuento":0.95,"total":21.30}"""),
        "venta.anulada" => (new VentaAnuladaEvento(MensajeId, 12, "caja.ñ", "Error de digitación.",
            [new LineaEvento(3, 2), new LineaEvento(7, 1)]),
            $$"""{"mensajeId":"{{MensajeId}}","ventaId":12,"usuario":"caja.ñ","motivo":"Error de digitación.","lineas":[{"productoId":3,"cantidad":2},{"productoId":7,"cantidad":1}]}"""),
        _ => throw new ArgumentOutOfRangeException(nameof(routingKey))
    };

    private static void VerificarJson(string esperado, string recibido)
    {
        using var contrato = JsonDocument.Parse(esperado);
        using var documento = JsonDocument.Parse(recibido);
        Assert.Equal(JsonValueKind.Object, documento.RootElement.ValueKind);
        Assert.Equal(MensajeId, documento.RootElement.GetProperty("mensajeId").GetString());
        Assert.True(JsonElement.DeepEquals(contrato.RootElement, documento.RootElement),
            $"El JSON debe conservar exactamente los campos y valores contractuales. Recibido: {recibido}");
    }

    private sealed class Entorno : IDisposable
    {
        public ServiceCollection Servicios { get; } = new();
        public List<string> Pasos { get; } = [];
        public List<CanalSimulado> Canales { get; } = [];
        public RepositorioOutboxFalso Repositorio { get; }
        public Action<CanalSimulado> Responder { get; set; } = canal => canal.Confirmar();
        public int Aperturas { get; private set; }
        private readonly ConexionRabbitMq conexion;

        public Entorno()
        {
            var configuracion = Configuracion();
            Repositorio = new RepositorioOutboxFalso(Pasos);
            var conexionSimulada = Dobles.Crear<IConnection>((metodo, _) => metodo.Name switch
            {
                "get_IsOpen" => true,
                "CreateModel" => CrearCanal(),
                "Abort" or "Dispose" => null,
                _ => throw new NotSupportedException(metodo.Name)
            });
            conexion = new ConexionRabbitMq(new RabbitMqOpciones(configuracion), () =>
            {
                Aperturas++;
                return conexionSimulada;
            }, (_, _) => throw new Xunit.Sdk.XunitException("No debe reintentar una conexión simulada."),
                NullLogger<ConexionRabbitMq>.Instance);
            Servicios.AddSingleton<IConfiguration>(configuracion);
            Servicios.AddSingleton<IOutboxRepository>(Repositorio);
            Servicios.AddSingleton(conexion);
            Servicios.AddVentasMensajeria(configuracion);
            Servicios.AddVentasOutbox();
        }

        private IModel CrearCanal()
        {
            var canal = new CanalSimulado(Pasos, canal => Responder(canal));
            Canales.Add(canal);
            return canal.Modelo;
        }

        public void Dispose() => conexion.Dispose();
    }

    private sealed class RelojManual : TimeProvider
    {
        private DateTimeOffset ahora = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => ahora;
        public void Avanzar(TimeSpan tiempo) => ahora += tiempo;
    }

    private sealed class RepositorioOutboxFalso(List<string> pasos) : IOutboxRepository
    {
        public List<OutboxMensaje> Mensajes { get; } = [];
        public List<long> Confirmados { get; } = [];
        public int Fallos { get; private set; }

        public Task GuardarAsync(string mensajeId, string routingKey, string payload, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            Mensajes.Add(new OutboxMensaje(Mensajes.Count + 1, mensajeId, routingKey, payload, 0));
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<OutboxMensaje>> ObtenerPendientesAsync(int maximo, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            return Task.FromResult<IReadOnlyList<OutboxMensaje>>(Mensajes
                .Where(m => !Confirmados.Contains(m.Id)).OrderBy(m => m.Id).Take(maximo).ToArray());
        }

        public Task MarcarConfirmadoAsync(long id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            pasos.Add("confirmado");
            Confirmados.Add(id);
            return Task.CompletedTask;
        }

        public Task RegistrarFalloAsync(long id, CancellationToken ct = default)
        {
            ct.ThrowIfCancellationRequested();
            pasos.Add("fallido");
            Fallos++;
            var indice = Mensajes.FindIndex(m => m.Id == id);
            Mensajes[indice] = Mensajes[indice] with { Intentos = Mensajes[indice].Intentos + 1 };
            return Task.CompletedTask;
        }
    }

    private sealed class CanalSimulado
    {
        private EventHandler<BasicAckEventArgs>? acks;
        private EventHandler<BasicNackEventArgs>? nacks;
        private EventHandler<BasicReturnEventArgs>? returns;
        private EventHandler<ShutdownEventArgs>? cierres;
        private readonly List<string> pasos;
        private bool confirma;
        public IModel Modelo { get; }
        public IBasicProperties Propiedades { get; }
        public string? Exchange { get; private set; }
        public string? RoutingKey { get; private set; }
        public bool Mandatory { get; private set; }
        public byte[] Cuerpo { get; private set; } = [];
        public int Publicaciones { get; private set; }
        public int Liberaciones { get; private set; }
        public int Suscripciones => (acks?.GetInvocationList().Length ?? 0) + (nacks?.GetInvocationList().Length ?? 0) +
            (returns?.GetInvocationList().Length ?? 0) + (cierres?.GetInvocationList().Length ?? 0);

        public CanalSimulado(List<string> pasos, Action<CanalSimulado> responder)
        {
            this.pasos = pasos;
            var propiedades = new Dictionary<string, object?>();
            Propiedades = Dobles.Crear<IBasicProperties>((metodo, args) =>
            {
                if (metodo.Name.StartsWith("set_", StringComparison.Ordinal))
                {
                    propiedades[metodo.Name[4..]] = args![0];
                    return null;
                }
                if (metodo.Name.StartsWith("get_", StringComparison.Ordinal)) return propiedades[metodo.Name[4..]];
                throw new NotSupportedException(metodo.Name);
            });
            Modelo = Dobles.Crear<IModel>((metodo, args) =>
            {
                switch (metodo.Name)
                {
                    case "ExchangeDeclare" or "QueueDeclare" or "QueueBind": return null;
                    case "ConfirmSelect": confirma = true; return null;
                    case "get_NextPublishSeqNo": return 1UL;
                    case "CreateBasicProperties": return Propiedades;
                    case "BasicPublish":
                        Assert.True(confirma);
                        Assert.Equal(4, Suscripciones);
                        Assert.Same(Propiedades, args![3]);
                        Publicaciones++;
                        Exchange = (string)args[0]!;
                        RoutingKey = (string)args[1]!;
                        Mandatory = (bool)args[2]!;
                        Cuerpo = ((ReadOnlyMemory<byte>)args[4]!).ToArray();
                        pasos.Add("publicar");
                        responder(this);
                        return null;
                    case "add_BasicAcks": acks += (EventHandler<BasicAckEventArgs>)args![0]!; return null;
                    case "remove_BasicAcks": acks -= (EventHandler<BasicAckEventArgs>)args![0]!; return null;
                    case "add_BasicNacks": nacks += (EventHandler<BasicNackEventArgs>)args![0]!; return null;
                    case "remove_BasicNacks": nacks -= (EventHandler<BasicNackEventArgs>)args![0]!; return null;
                    case "add_BasicReturn": returns += (EventHandler<BasicReturnEventArgs>)args![0]!; return null;
                    case "remove_BasicReturn": returns -= (EventHandler<BasicReturnEventArgs>)args![0]!; return null;
                    case "add_ModelShutdown": cierres += (EventHandler<ShutdownEventArgs>)args![0]!; return null;
                    case "remove_ModelShutdown": cierres -= (EventHandler<ShutdownEventArgs>)args![0]!; return null;
                    case "Dispose": Liberaciones++; return null;
                    default: throw new NotSupportedException(metodo.Name);
                }
            });
        }

        public void Confirmar()
        {
            pasos.Add("ack");
            acks?.Invoke(Modelo, new BasicAckEventArgs { DeliveryTag = 1 });
        }

        public void Rechazar() => nacks?.Invoke(Modelo, new BasicNackEventArgs { DeliveryTag = 1 });
        public void Devolver() => returns?.Invoke(Modelo, new BasicReturnEventArgs { ReplyCode = 312, ReplyText = "NO_ROUTE" });
    }
}
