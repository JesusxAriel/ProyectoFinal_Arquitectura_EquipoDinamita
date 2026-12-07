using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Productos.Adapters.In.Messaging;
using RabbitMQ.Client;
using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging.Integration;

internal sealed class EntornoRabbitMqPrueba : IAsyncDisposable
{
    public const string ColaProductos = "productos.queue";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly HttpClient administracion;
    private readonly List<string> colasPropias = [];
    private readonly string prefijo = $"productos_test_{Guid.NewGuid():N}";
    private string? politicaPropia;
    private string? exchangeRechazos;
    private bool exchangePropio;
    private bool colaProductosPropia;
    private IConnection? conexionSonda;
    private IModel? canalSonda;
    private readonly CancellationTokenSource limite = new(TimeSpan.FromSeconds(60));

    public CancellationToken Ct => limite.Token;
    public ConexionRabbitMq Conexion { get; }
    public RabbitMqOpciones Opciones { get; }
    public IModel Sonda => canalSonda!;
    public RabbitPublisher Publicador { get; }

    private EntornoRabbitMqPrueba()
    {
        var texto = Environment.GetEnvironmentVariable(ConfiguracionRabbitMqPrueba.Variable);
        if (string.IsNullOrWhiteSpace(texto)) throw new InvalidOperationException("Falta la configuración aislada de RabbitMQ.");
        using var documento = JsonDocument.Parse(texto);
        var raiz = documento.RootElement;
        var host = raiz.GetProperty("Host").GetString();
        var usuario = raiz.GetProperty("User").GetString();
        var clave = raiz.GetProperty("Password").GetString();
        // El puerto 5672 es interno: el SDK debe compartir la red del broker temporal.
        if (host != "127.0.0.1" || raiz.GetProperty("Broker").GetString() != ConfiguracionRabbitMqPrueba.Broker ||
            usuario is null || !usuario.StartsWith("productos_test_", StringComparison.Ordinal) ||
            !Guid.TryParse(usuario["productos_test_".Length..], out var id) || id == Guid.Empty ||
            string.IsNullOrWhiteSpace(clave) || clave.Length < 32)
            throw new InvalidOperationException("Solo se permite el broker temporal de Productos con credenciales exclusivas de pruebas.");

        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RabbitMQ:Host"] = host, ["RabbitMQ:User"] = usuario,
            ["RabbitMQ:Password"] = clave, ["RabbitMQ:Exchange"] = "saga.exchange"
        }).Build();
        Opciones = new RabbitMqOpciones(configuracion);
        Conexion = new ConexionRabbitMq(Opciones, NullLogger<ConexionRabbitMq>.Instance);
        Publicador = new RabbitPublisher(Conexion, Opciones);
        administracion = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:15672/api/"), Timeout = TimeSpan.FromSeconds(5) };
        administracion.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes($"{usuario}:{clave}")));
    }

    public static async Task<EntornoRabbitMqPrueba> CrearAsync()
    {
        var entorno = new EntornoRabbitMqPrueba();
        try
        {
            var identidad = await entorno.LeerAsync("overview");
            if (identidad.GetProperty("node").GetString() != $"rabbit@{ConfiguracionRabbitMqPrueba.Broker}" ||
                identidad.GetProperty("cluster_name").GetString() != ConfiguracionRabbitMqPrueba.Broker)
                throw new InvalidOperationException("La identidad real del broker no coincide: no se abrirá AMQP ni se limpiarán recursos ajenos.");
            await entorno.ExigirAusenteAsync($"queues/%2F/{ColaProductos}");
            await entorno.ExigirAusenteAsync("exchanges/%2F/saga.exchange");
            entorno.exchangePropio = true;
            using (entorno.Conexion.CrearCanal(entorno.Ct)) { }
            entorno.conexionSonda = entorno.Opciones.CrearFabrica().CreateConnection($"{entorno.prefijo}_sonda");
            entorno.canalSonda = entorno.conexionSonda.CreateModel();
            return entorno;
        }
        catch
        {
            await entorno.DisposeAsync();
            throw;
        }
    }

    private async Task ExigirAusenteAsync(string ruta)
    {
        using var respuesta = await administracion.GetAsync(ruta, Ct);
        if (respuesta.StatusCode != HttpStatusCode.NotFound)
            throw new InvalidOperationException("Existe un recurso contractual previo o no se pudo verificar su ausencia. No se modificará.");
    }

    public async Task<JsonElement> LeerAsync(string ruta)
    {
        using var respuesta = await administracion.GetAsync(ruta, Ct);
        respuesta.EnsureSuccessStatusCode();
        using var documento = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(Ct));
        return documento.RootElement.Clone();
    }

    public async Task EsperarAsync(Func<Task<bool>> condicion, string descripcion)
    {
        var reloj = Stopwatch.StartNew();
        while (!await condicion())
        {
            if (reloj.Elapsed > TimeSpan.FromSeconds(20))
                throw new TimeoutException($"RabbitMQ no alcanzó la condición esperada: {descripcion}.");
            await Task.Delay(100, Ct);
        }
    }

    public string CrearCola(string routingKey)
    {
        var nombre = $"{prefijo}_{colasPropias.Count}";
        Sonda.QueueDeclare(nombre, durable: false, exclusive: false, autoDelete: false, arguments: null);
        colasPropias.Add(nombre);
        Sonda.QueueBind(nombre, "saga.exchange", routingKey);
        return nombre;
    }

    public async Task<BasicGetResult> RecibirAsync(string cola)
    {
        BasicGetResult? recibido = null;
        await EsperarAsync(() => Task.FromResult((recibido = Sonda.BasicGet(cola, autoAck: true)) is not null), "recepción en cola de pruebas");
        return recibido!;
    }

    public void Enviar(string routingKey, object evento) => EnviarJson(routingKey, JsonSerializer.Serialize(evento, evento.GetType(), Json));

    public void EnviarJson(string routingKey, string json)
    {
        Sonda.ConfirmSelect();
        var propiedades = Sonda.CreateBasicProperties();
        propiedades.ContentType = "application/json";
        Sonda.BasicPublish("saga.exchange", routingKey, mandatory: true, propiedades, Encoding.UTF8.GetBytes(json));
        Sonda.WaitForConfirmsOrDie(TimeSpan.FromSeconds(5));
    }

    public async Task<string> PrepararConsumidorAsync()
    {
        await ExigirAusenteAsync($"queues/%2F/{ColaProductos}");
        // Solo tras comprobar la ausencia se autoriza limpiar la cola que creará nuestro consumidor.
        colaProductosPropia = true;
        exchangeRechazos = $"{prefijo}_rechazos";
        Sonda.ExchangeDeclare(exchangeRechazos, ExchangeType.Direct);
        var rechazos = $"{prefijo}_descartados";
        Sonda.QueueDeclare(rechazos, durable: false, exclusive: false, autoDelete: false, arguments: null);
        colasPropias.Add(rechazos);
        Sonda.QueueBind(rechazos, exchangeRechazos, "rechazado");
        politicaPropia = $"{prefijo}_politica";
        // Instrumentación externa del broker temporal: permite observar BasicNack(requeue:false).
        var politica = new
        {
            pattern = "^productos[.]queue$", priority = 10,
            definition = new Dictionary<string, string>
            {
                ["dead-letter-exchange"] = exchangeRechazos, ["dead-letter-routing-key"] = "rechazado"
            }
        };
        using var respuesta = await administracion.PutAsync($"policies/%2F/{politicaPropia}",
            new StringContent(JsonSerializer.Serialize(politica), Encoding.UTF8, "application/json"), Ct);
        respuesta.EnsureSuccessStatusCode();
        return rechazos;
    }

    public async Task EsperarSuscripcionAsync()
    {
        await EsperarAsync(async () =>
        {
            using var respuesta = await administracion.GetAsync($"queues/%2F/{ColaProductos}", Ct);
            if (respuesta.StatusCode == HttpStatusCode.NotFound) return false;
            respuesta.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync(Ct));
            return json.RootElement.TryGetProperty("consumers", out var consumidores) && consumidores.GetInt32() == 1;
        }, "suscripción real de productos.queue");
    }

    public Task EsperarMetricaAsync(string nombre, int esperado) => EsperarAsync(async () =>
    {
        var cola = await LeerAsync($"queues/%2F/{ColaProductos}");
        return cola.TryGetProperty(nombre, out var valor) && valor.GetInt32() == esperado;
    }, $"{nombre} = {esperado}");

    public Task EsperarAckAsync(int esperado) => EsperarAsync(async () =>
    {
        var cola = await LeerAsync($"queues/%2F/{ColaProductos}");
        return cola.TryGetProperty("message_stats", out var estadisticas) &&
            estadisticas.TryGetProperty("ack", out var ack) && ack.GetInt32() == esperado;
    }, $"ACK efectivo del broker = {esperado}");

    public async Task CerrarConexionAsync(string nombre)
    {
        using var respuesta = await administracion.DeleteAsync($"connections/{Uri.EscapeDataString(nombre)}", Ct);
        respuesta.EnsureSuccessStatusCode();
    }

    public async Task CerrarConexionProductivaAsync()
    {
        await EsperarAsync(async () => (await LeerAsync("connections")).GetArrayLength() == 2,
            "conexión propia y sonda identificada");
        var conexiones = await LeerAsync("connections");
        var objetivo = Assert.Single(conexiones.EnumerateArray(), c =>
            !c.GetProperty("client_properties").TryGetProperty("connection_name", out var nombre) ||
            !nombre.GetString()!.EndsWith("_sonda", StringComparison.Ordinal));
        await CerrarConexionAsync(objetivo.GetProperty("name").GetString()!);
    }

    public void VerificarSinEntregasPendientes()
    {
        Assert.Equal(0u, Sonda.QueueDeclarePassive(ColaProductos).MessageCount);
        Assert.Null(Sonda.BasicGet(ColaProductos, autoAck: true));
    }

    public static void VerificarRechazo(BasicGetResult mensaje)
    {
        var muertes = Assert.IsType<List<object>>(mensaje.BasicProperties.Headers["x-death"]);
        var muerte = Assert.IsAssignableFrom<IDictionary<string, object>>(Assert.Single(muertes));
        Assert.Equal("rejected", Encoding.UTF8.GetString(Assert.IsType<byte[]>(muerte["reason"])));
        Assert.Equal(ColaProductos, Encoding.UTF8.GetString(Assert.IsType<byte[]>(muerte["queue"])));
        Assert.Equal(1L, Convert.ToInt64(muerte["count"]));
    }

    private async Task EliminarPropioAsync(string ruta)
    {
        using var respuesta = await administracion.DeleteAsync(ruta);
        if (respuesta.StatusCode != HttpStatusCode.NotFound) respuesta.EnsureSuccessStatusCode();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            canalSonda?.Dispose();
            conexionSonda?.Dispose();
            Conexion.Dispose();
            if (colaProductosPropia) await EliminarPropioAsync($"queues/%2F/{ColaProductos}");
            foreach (var cola in colasPropias) await EliminarPropioAsync($"queues/%2F/{cola}");
            if (politicaPropia is not null) await EliminarPropioAsync($"policies/%2F/{politicaPropia}");
            if (exchangeRechazos is not null) await EliminarPropioAsync($"exchanges/%2F/{exchangeRechazos}");
            if (exchangePropio) await EliminarPropioAsync("exchanges/%2F/saga.exchange");
            // Verificar la eliminación de todos los recursos que esta prueba creó.
            if (colaProductosPropia) await ExigirAusenteAsync($"queues/%2F/{ColaProductos}");
            foreach (var cola in colasPropias) await ExigirAusenteAsync($"queues/%2F/{cola}");
            if (politicaPropia is not null) await ExigirAusenteAsync($"policies/%2F/{politicaPropia}");
            if (exchangeRechazos is not null) await ExigirAusenteAsync($"exchanges/%2F/{exchangeRechazos}");
            if (exchangePropio) await ExigirAusenteAsync("exchanges/%2F/saga.exchange");
        }
        finally
        {
            administracion.Dispose();
            limite.Dispose();
        }
    }
}
