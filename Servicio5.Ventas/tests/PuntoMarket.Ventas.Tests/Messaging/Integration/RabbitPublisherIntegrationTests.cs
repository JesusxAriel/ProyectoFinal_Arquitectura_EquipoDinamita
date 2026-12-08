using System.Text.Json;
using PuntoMarket.Ventas.Application.Eventos;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Messaging.Integration;

[Collection(ColeccionRabbitMqPrueba.Nombre)]
[Trait("Categoria", "IntegracionRabbitMq")]
public sealed class RabbitPublisherIntegrationTests
{
    [RabbitMqFact]
    public Task Venta_creada_se_enruta_con_su_contrato_original() => PublicarAsync("venta.creada");

    [RabbitMqFact]
    public Task Venta_confirmada_se_enruta_con_importes_fecha_y_cliente() => PublicarAsync("venta.confirmada");

    [RabbitMqFact]
    public Task Venta_anulada_se_enruta_con_motivo_y_lineas() => PublicarAsync("venta.anulada");

    private static async Task PublicarAsync(string routingKey)
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        var cola = entorno.CrearCola(routingKey);
        var id = Guid.NewGuid().ToString().ToUpperInvariant();
        object evento = routingKey switch
        {
            "venta.creada" => new VentaCreadaEvento(id, 12, "caja.ñ", [new LineaEvento(3, 2), new LineaEvento(7, 1)]),
            "venta.confirmada" => new VentaConfirmadaEvento(id, 12, "caja.ñ", "V-20261208-0012",
                new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc), new ClienteEvento(4, "1234567", "Juan Pérez"),
                [new LineaConfirmadaEvento(3, "Café ☕", 2, 9.50m, 19m)], 19m, 0.95m, 18.05m),
            "venta.anulada" => new VentaAnuladaEvento(id, 12, "caja.ñ", "Error de digitación.", [new LineaEvento(3, 2)]),
            _ => throw new ArgumentOutOfRangeException(nameof(routingKey))
        };

        // Completar esta tarea implica haber recibido el publisher confirm real.
        await entorno.Publicador.PublicarAsync(routingKey, evento, entorno.Ct);

        var recibido = await entorno.RecibirAsync(cola);
        Assert.Equal(routingKey, recibido.RoutingKey);
        Assert.Equal("saga.exchange", recibido.Exchange);
        Assert.Equal(id, recibido.BasicProperties.MessageId);
        Assert.Equal("application/json", recibido.BasicProperties.ContentType);
        Assert.Equal("utf-8", recibido.BasicProperties.ContentEncoding);
        Assert.Equal(2, recibido.BasicProperties.DeliveryMode);
        using var json = JsonDocument.Parse(recibido.Body);
        Assert.Equal(JsonValueKind.Object, json.RootElement.ValueKind);
        Assert.Equal(id, json.RootElement.GetProperty("mensajeId").GetString());
        Assert.False(json.RootElement.TryGetProperty("MensajeId", out _));
        var esperado = JsonSerializer.SerializeToElement(evento, evento.GetType(), EntornoRabbitMqPrueba.Json);
        Assert.True(JsonElement.DeepEquals(esperado, json.RootElement));
        var exchange = await entorno.LeerAsync("exchanges/%2F/saga.exchange");
        Assert.Equal("topic", exchange.GetProperty("type").GetString());
        Assert.True(exchange.GetProperty("durable").GetBoolean());
    }

    [RabbitMqFact]
    public async Task Publicacion_obligatoria_sin_binding_es_devuelta_por_el_broker()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        // Todas las claves de Ventas tienen cola desde que conecta; se borra la de Productos (propia de esta
        // prueba) para dejar venta.creada sin destino.
        entorno.Sonda.QueueDelete("productos.queue", ifUnused: false, ifEmpty: false);
        var evento = new VentaCreadaEvento(Guid.NewGuid().ToString(), 12, "caja.prueba", [new LineaEvento(3, 2)]);

        var error = await Assert.ThrowsAsync<IOException>(() => entorno.Publicador.PublicarAsync("venta.creada", evento, entorno.Ct));

        Assert.Contains("sin enrutar", error.Message);
    }

    [RabbitMqFact]
    public async Task Conexion_cerrada_por_el_broker_se_reabre_en_la_siguiente_publicacion()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        var cola = entorno.CrearCola("venta.creada");
        await entorno.EsperarAsync(async () => (await entorno.LeerAsync("connections")).GetArrayLength() == 2,
            "registro de la conexión propia y la sonda");
        var conexiones = await entorno.LeerAsync("connections");
        // Solo existen la conexión de producción y la sonda identificada de esta prueba serializada.
        var objetivo = Assert.Single(conexiones.EnumerateArray(), c =>
            !c.GetProperty("client_properties").TryGetProperty("connection_name", out var nombre) ||
            !nombre.GetString()!.EndsWith("_sonda", StringComparison.Ordinal));
        using var canalAnterior = entorno.Conexion.CrearCanal(entorno.Ct);
        await entorno.CerrarConexionAsync(objetivo.GetProperty("name").GetString()!);
        await entorno.EsperarAsync(() => Task.FromResult(!canalAnterior.IsOpen), "cierre efectivo de la conexión propia");
        var id = Guid.NewGuid().ToString();

        await entorno.Publicador.PublicarAsync("venta.creada", new VentaCreadaEvento(id, 12, "caja.prueba", [new LineaEvento(3, 2)]), entorno.Ct);

        Assert.Equal(id, (await entorno.RecibirAsync(cola)).BasicProperties.MessageId);
    }
}
