using System.Collections.Concurrent;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;
using Xunit;
using Dobles = PuntoMarket.Ventas.Tests.Messaging.ConexionRabbitMqTests.InterfazSimulada;

namespace PuntoMarket.Ventas.Tests.Messaging;

public sealed class RabbitPublisherTests
{
    private static RabbitMqOpciones Opciones() => new(RabbitMqOpcionesTests.Configuracion());
    private static object Evento(string mensajeId = "c9aa85db-c460-4616-bf45-5af6b4795431") => new
    {
        MensajeId = mensajeId,
        VentaId = 12,
        Usuario = "caja.ñ",
        Lineas = new[] { new { ProductoId = 3, Descripcion = "Café ☕", Cantidad = 2 } }
    };

    [Fact]
    public async Task Implementa_el_puerto_oficial_y_publica_a_traves_de_IEventPublisher()
    {
        var canal = new CanalSimulado();
        IEventPublisher publisher = Crear(canal);

        await publisher.PublicarAsync("venta.creada", Evento());

        Assert.Equal(1, canal.Publicaciones);
        Assert.Equal("venta.creada", canal.RoutingKey);
        VerificarLiberacion(canal);
    }

    [Theory]
    [InlineData("venta.creada")]
    [InlineData("venta.confirmada")]
    [InlineData("venta.anulada")]
    public async Task Publica_el_evento_original_en_UTF8_camelCase_persistente_y_mandatory(string routingKey)
    {
        var canal = new CanalSimulado();
        var evento = Evento(Guid.NewGuid().ToString());
        var publisher = Crear(canal);

        await publisher.PublicarAsync(routingKey, evento);

        Assert.Equal("saga.exchange", canal.Exchange);
        Assert.Equal(routingKey, canal.RoutingKey);
        Assert.True(canal.Mandatory);
        Assert.Equal("application/json", canal.Propiedades.ContentType);
        Assert.Equal("utf-8", canal.Propiedades.ContentEncoding);
        Assert.Equal(2, canal.Propiedades.DeliveryMode);
        var jsonEsperado = JsonSerializer.Serialize(evento, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(Encoding.UTF8.GetBytes(jsonEsperado), canal.Cuerpo);
        using var documento = JsonDocument.Parse(canal.Cuerpo);
        var raiz = documento.RootElement;
        Assert.Equal(12, raiz.GetProperty("ventaId").GetInt32());
        Assert.False(raiz.TryGetProperty("VentaId", out _));
        Assert.Equal("Café ☕", raiz.GetProperty("lineas")[0].GetProperty("descripcion").GetString());
        Assert.Equal("caja.ñ", raiz.GetProperty("usuario").GetString());
        Assert.Equal(raiz.GetProperty("mensajeId").GetString(), canal.Propiedades.MessageId);
        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Theory]
    [InlineData("c9aa85db-c460-4616-bf45-5af6b4795431")]
    [InlineData("C9AA85DB-C460-4616-BF45-5AF6B4795431")]
    [InlineData("C9AA85DBC4604616BF455AF6B4795431")]
    [InlineData("{C9AA85DB-C460-4616-BF45-5AF6B4795431}")]
    public async Task GUID_valido_se_conserva_literalmente_sin_normalizarlo(string mensajeId)
    {
        var canal = new CanalSimulado();

        await Crear(canal).PublicarAsync("venta.creada", Evento(mensajeId));

        using var documento = JsonDocument.Parse(canal.Cuerpo);
        Assert.Equal(mensajeId, documento.RootElement.GetProperty("mensajeId").GetString());
        Assert.Equal(mensajeId, canal.Propiedades.MessageId);
        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Theory]
    [InlineData("venta.creada", false)]
    [InlineData("venta.creada", true)]
    [InlineData("venta.confirmada", false)]
    [InlineData("venta.confirmada", true)]
    [InlineData("venta.anulada", false)]
    [InlineData("venta.anulada", true)]
    public async Task Acepta_eventos_oficiales_y_JsonElement_de_Outbox_con_el_mismo_identificador(string routingKey, bool comoJsonElement)
    {
        var mensajeId = Guid.NewGuid().ToString();
        object evento = routingKey switch
        {
            "venta.creada" => new VentaCreadaEvento(mensajeId, 12, "caja.ñ", [new LineaEvento(3, 2)]),
            "venta.confirmada" => new VentaConfirmadaEvento(mensajeId, 12, "caja.ñ", "V-20261208-0012",
                new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc), new ClienteEvento(4, "1234567", "Juan Pérez"),
                [new LineaConfirmadaEvento(3, "Café", 2, 9.50m, 19m)], 19m, 0.95m, 18.05m),
            "venta.anulada" => new VentaAnuladaEvento(mensajeId, 12, "caja.ñ", "Error de digitación.", [new LineaEvento(3, 2)]),
            _ => throw new ArgumentOutOfRangeException(nameof(routingKey))
        };
        var esperado = JsonSerializer.SerializeToElement(evento, evento.GetType(), new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var canal = new CanalSimulado();

        await Crear(canal).PublicarAsync(routingKey, comoJsonElement ? esperado.Clone() : evento);

        using var documento = JsonDocument.Parse(canal.Cuerpo);
        Assert.Equal(JsonValueKind.Object, documento.RootElement.ValueKind);
        Assert.True(JsonElement.DeepEquals(esperado, documento.RootElement));
        Assert.Equal(mensajeId, documento.RootElement.GetProperty("mensajeId").GetString());
        Assert.Equal(mensajeId, canal.Propiedades.MessageId);
        Assert.Equal(routingKey, canal.RoutingKey);
        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Espera_la_confirmacion_y_no_confunde_otras_secuencias()
    {
        var canal = new CanalSimulado { AlPublicar = _ => { } };
        var publisher = Crear(canal, TimeSpan.FromSeconds(5));

        var pendiente = publisher.PublicarAsync("venta.creada", Evento());
        Assert.False(pendiente.IsCompleted);
        canal.Confirmar(2, false);
        canal.Confirmar(0, true);
        Assert.False(pendiente.IsCompleted);
        canal.Confirmar(2, true);
        await pendiente;

        VerificarLiberacion(canal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Nack_no_se_considera_exito_ni_se_reintenta(bool multiple)
    {
        var canal = new CanalSimulado { AlPublicar = c => c.Rechazar(multiple ? 2UL : 1UL, multiple) };

        var error = await Assert.ThrowsAsync<IOException>(() => Crear(canal).PublicarAsync("venta.creada", Evento()));

        Assert.Contains("NACK", error.Message);
        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Return_seguido_de_ack_sigue_siendo_una_publicacion_fallida()
    {
        var canal = new CanalSimulado
        {
            AlPublicar = c => { c.Devolver(); c.Confirmar(); }
        };

        var error = await Assert.ThrowsAsync<IOException>(() => Crear(canal).PublicarAsync("venta.creada", Evento()));

        Assert.Contains("sin enrutar", error.Message);
        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Detecta_un_return_recibido_durante_la_espera()
    {
        var canal = new CanalSimulado { AlPublicar = _ => { } };
        var pendiente = Crear(canal, TimeSpan.FromSeconds(5)).PublicarAsync("venta.creada", Evento());

        canal.Devolver();

        await Assert.ThrowsAsync<IOException>(() => pendiente);
        VerificarLiberacion(canal);
    }

    [Theory]
    [InlineData("publicacion")]
    [InlineData("confirmSelect")]
    [InlineData("propiedades")]
    public async Task Errores_sincronos_se_propagan_y_liberan_el_canal(string etapa)
    {
        var error = new IOException("Error simulado.");
        var canal = new CanalSimulado { EtapaConError = etapa, Error = error };

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => Crear(canal).PublicarAsync("venta.creada", Evento())));
        Assert.InRange(canal.Publicaciones, 0, 1);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Cierre_del_canal_durante_confirmacion_se_propaga()
    {
        var canal = new CanalSimulado { AlPublicar = c => c.Cerrar() };

        await Assert.ThrowsAsync<OperationInterruptedException>(() => Crear(canal).PublicarAsync("venta.creada", Evento()));

        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Ausencia_de_confirmacion_produce_timeout_y_libera_el_canal()
    {
        var canal = new CanalSimulado { AlPublicar = _ => { } };

        var error = await Assert.ThrowsAsync<TimeoutException>(() => Crear(canal).PublicarAsync("venta.creada", Evento()));

        Assert.Contains("no confirmó", error.Message);
        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Cancelacion_previa_no_crea_un_canal()
    {
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var publisher = new RabbitPublisher(_ => throw new Xunit.Sdk.XunitException("No debe crear un canal."), Opciones(), TimeSpan.FromSeconds(5));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => publisher.PublicarAsync("venta.creada", Evento(), cancelacion.Token));
    }

    [Fact]
    public async Task Cancelacion_antes_de_publicar_no_envia_y_libera_el_canal()
    {
        using var cancelacion = new CancellationTokenSource();
        var canal = new CanalSimulado { AlSeleccionarConfirms = cancelacion.Cancel };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Crear(canal).PublicarAsync("venta.creada", Evento(), cancelacion.Token));

        Assert.Equal(0, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Cancelacion_despues_de_enviar_se_propaga_sin_republicar()
    {
        using var cancelacion = new CancellationTokenSource();
        var canal = new CanalSimulado { AlPublicar = _ => cancelacion.Cancel() };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Crear(canal).PublicarAsync("venta.creada", Evento(), cancelacion.Token));

        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Fact]
    public async Task Cancelacion_durante_la_espera_libera_el_canal()
    {
        using var cancelacion = new CancellationTokenSource();
        var canal = new CanalSimulado { AlPublicar = _ => { } };
        var pendiente = Crear(canal, TimeSpan.FromSeconds(5)).PublicarAsync("venta.creada", Evento(), cancelacion.Token);

        cancelacion.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => pendiente);
        Assert.Equal(1, canal.Publicaciones);
        VerificarLiberacion(canal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("venta.Creada")]
    [InlineData("stock.descontado")]
    [InlineData("otro.evento")]
    public async Task Rechaza_routing_keys_no_contractuales_sin_crear_canales(string? routingKey)
    {
        var publisher = new RabbitPublisher(_ => throw new Xunit.Sdk.XunitException("No debe crear un canal."), Opciones(), TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublicarAsync(routingKey!, Evento()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    [InlineData("id-original")]
    [InlineData("c9aa85db-c460-4616-bf45-5af6b479543Z")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    [InlineData("00000000000000000000000000000000")]
    public async Task No_inventa_identificadores_para_eventos_con_id_invalido(string? mensajeId)
    {
        var aperturas = 0;
        var publisher = new RabbitPublisher(_ =>
        {
            aperturas++;
            throw new Xunit.Sdk.XunitException("No debe crear un canal.");
        }, Opciones(), TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublicarAsync("venta.creada", new { MensajeId = mensajeId }));
        var json = JsonSerializer.SerializeToElement(new { MensajeId = mensajeId }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublicarAsync("venta.creada", json));
        Assert.Equal(0, aperturas);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("{\"mensajeId\":123}")]
    [InlineData("{\"mensajeId\":true}")]
    [InlineData("{\"mensajeId\":[]}")]
    [InlineData("{\"mensajeId\":{}}")]
    public async Task Rechaza_identificador_ausente_o_de_tipo_incorrecto_sin_abrir_canales(string json)
    {
        var aperturas = 0;
        var publisher = new RabbitPublisher(_ =>
        {
            aperturas++;
            throw new Xunit.Sdk.XunitException("No debe crear un canal.");
        }, Opciones(), TimeSpan.FromSeconds(5));
        using var documento = JsonDocument.Parse(json);

        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublicarAsync("venta.creada", documento.RootElement.Clone()));

        Assert.Equal(0, aperturas);
    }

    [Fact]
    public async Task Rechaza_eventos_sin_mensajeId_y_eventos_nulos()
    {
        var publisher = new RabbitPublisher(_ => throw new Xunit.Sdk.XunitException("No debe crear un canal."), Opciones(), TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<ArgumentException>(() => publisher.PublicarAsync("venta.creada", new { VentaId = 12 }));
        await Assert.ThrowsAsync<ArgumentNullException>(() => publisher.PublicarAsync("venta.creada", null!));
    }

    [Fact]
    public async Task Error_de_serializacion_no_crea_un_canal()
    {
        var evento = new Dictionary<string, object> { ["mensajeId"] = Guid.NewGuid().ToString() };
        evento["ciclo"] = evento;
        var publisher = new RabbitPublisher(_ => throw new Xunit.Sdk.XunitException("No debe crear un canal."), Opciones(), TimeSpan.FromSeconds(5));

        await Assert.ThrowsAsync<JsonException>(() => publisher.PublicarAsync("venta.creada", evento));
    }

    [Fact]
    public async Task Fallo_al_crear_el_canal_se_propaga_sin_reintentos_del_publicador()
    {
        var error = new IOException("No se pudo abrir el canal simulado.");
        var intentos = 0;
        var publisher = new RabbitPublisher(_ => { intentos++; throw error; }, Opciones(), TimeSpan.FromSeconds(5));

        Assert.Same(error, await Assert.ThrowsAsync<IOException>(() => publisher.PublicarAsync("venta.creada", Evento())));
        Assert.Equal(1, intentos);
    }

    [Fact]
    public async Task Publicaciones_concurrentes_reutilizan_la_conexion_con_canales_independientes()
    {
        var opciones = Opciones();
        var canales = new ConcurrentBag<CanalSimulado>();
        var aperturas = 0;
        var liberacionesConexion = 0;
        var conexionSimulada = Dobles.Crear<IConnection>((metodo, _) => metodo.Name switch
        {
            "get_IsOpen" => true,
            "CreateModel" => CrearModelo(),
            "Abort" => null,
            "Dispose" => LiberarConexion(),
            _ => throw new NotSupportedException(metodo.Name)
        });
        using var conexion = new ConexionRabbitMq(opciones, () =>
        {
            Interlocked.Increment(ref aperturas);
            return conexionSimulada;
        }, (_, _) => throw new Xunit.Sdk.XunitException("No debe reintentar."), NullLogger<ConexionRabbitMq>.Instance);
        var publisher = new RabbitPublisher(conexion, opciones);

        var identificadores = Enumerable.Range(0, 20).Select(_ => Guid.NewGuid().ToString()).ToArray();
        await Task.WhenAll(identificadores.Select(id => Task.Run(() => publisher.PublicarAsync("venta.creada", Evento(id)))));

        Assert.Equal(1, aperturas);
        Assert.Equal(0, liberacionesConexion);
        Assert.Equal(20, canales.Count);
        Assert.Equal(20, canales.Select(c => c.Modelo).Distinct().Count());
        Assert.Equal(20, canales.Select(c => c.Propiedades.MessageId).Distinct().Count());
        Assert.Equal(identificadores.OrderBy(id => id), canales.Select(c => c.Propiedades.MessageId).OrderBy(id => id));
        Assert.All(canales, c => { Assert.Equal(1, c.Publicaciones); VerificarLiberacion(c); });

        IModel CrearModelo()
        {
            var canal = new CanalSimulado();
            canales.Add(canal);
            return canal.Modelo;
        }
        object? LiberarConexion() { Interlocked.Increment(ref liberacionesConexion); return null; }
    }

    private static RabbitPublisher Crear(CanalSimulado canal, TimeSpan? espera = null) =>
        new(_ => canal.Modelo, Opciones(), espera ?? TimeSpan.FromMilliseconds(50));

    private static void VerificarLiberacion(CanalSimulado canal)
    {
        Assert.Equal(1, canal.Liberaciones);
        Assert.Equal(0, canal.Suscripciones);
    }

    private sealed class CanalSimulado
    {
        private EventHandler<BasicAckEventArgs>? acks;
        private EventHandler<BasicNackEventArgs>? nacks;
        private EventHandler<BasicReturnEventArgs>? returns;
        private EventHandler<ShutdownEventArgs>? cierres;
        private bool confirma;
        public IModel Modelo { get; }
        public IBasicProperties Propiedades { get; }
        public Action<CanalSimulado> AlPublicar { get; init; } = c => c.Confirmar();
        public Action? AlSeleccionarConfirms { get; init; }
        public string? EtapaConError { get; init; }
        public Exception? Error { get; init; }
        public string? Exchange { get; private set; }
        public string? RoutingKey { get; private set; }
        public bool Mandatory { get; private set; }
        public byte[] Cuerpo { get; private set; } = [];
        public int Publicaciones { get; private set; }
        public int Liberaciones { get; private set; }
        public int Suscripciones => (acks?.GetInvocationList().Length ?? 0) + (nacks?.GetInvocationList().Length ?? 0) +
            (returns?.GetInvocationList().Length ?? 0) + (cierres?.GetInvocationList().Length ?? 0);

        public CanalSimulado()
        {
            var valoresPropiedades = new Dictionary<string, object?>();
            Propiedades = Dobles.Crear<IBasicProperties>((metodo, args) =>
            {
                if (metodo.Name.StartsWith("set_", StringComparison.Ordinal))
                {
                    valoresPropiedades[metodo.Name[4..]] = args![0];
                    return null;
                }
                if (metodo.Name.StartsWith("get_", StringComparison.Ordinal))
                    return valoresPropiedades[metodo.Name[4..]];
                throw new NotSupportedException(metodo.Name);
            });
            Modelo = Dobles.Crear<IModel>((metodo, args) =>
            {
                switch (metodo.Name)
                {
                    case "ExchangeDeclare" or "QueueDeclare" or "QueueBind": return null;
                    case "ConfirmSelect":
                        if (EtapaConError == "confirmSelect") throw Error!;
                        confirma = true;
                        AlSeleccionarConfirms?.Invoke();
                        return null;
                    case "get_NextPublishSeqNo": return 1UL;
                    case "CreateBasicProperties":
                        if (EtapaConError == "propiedades") throw Error!;
                        return Propiedades;
                    case "BasicPublish":
                        Assert.True(confirma);
                        Assert.Equal(4, Suscripciones);
                        Publicaciones++;
                        Exchange = (string)args![0]!;
                        RoutingKey = (string)args[1]!;
                        Mandatory = (bool)args[2]!;
                        Assert.Same(Propiedades, args[3]);
                        Cuerpo = ((ReadOnlyMemory<byte>)args[4]!).ToArray();
                        if (EtapaConError == "publicacion") throw Error!;
                        AlPublicar(this);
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

        public void Confirmar(ulong secuencia = 1, bool multiple = false) =>
            acks?.Invoke(Modelo, new BasicAckEventArgs { DeliveryTag = secuencia, Multiple = multiple });
        public void Rechazar(ulong secuencia, bool multiple) =>
            nacks?.Invoke(Modelo, new BasicNackEventArgs { DeliveryTag = secuencia, Multiple = multiple });
        public void Devolver() => returns?.Invoke(Modelo, new BasicReturnEventArgs { ReplyCode = 312, ReplyText = "NO_ROUTE" });
        public void Cerrar() => cierres?.Invoke(Modelo, new ShutdownEventArgs(ShutdownInitiator.Peer, 404, "Cierre simulado."));
    }
}
