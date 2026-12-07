using System.Text.Json;
using PuntoMarket.Productos.Application.Eventos;
using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging.Integration;

[Collection(ColeccionRabbitMqPrueba.Nombre)]
[Trait("Categoria", "IntegracionRabbitMq")]
public sealed class RabbitPublisherIntegrationTests
{
    [RabbitMqTheory]
    [InlineData("stock.descontado")]
    [InlineData("stock.fallido")]
    public async Task Publicacion_real_autenticada_conserva_contrato_propiedades_y_confirmacion(string ruta)
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        var cola = entorno.CrearCola(ruta);
        var id = Guid.NewGuid().ToString("B").ToUpperInvariant();
        object evento = ruta == "stock.descontado"
            ? new StockDescontadoEvento(id, 12, " caja.ñ ")
            : new StockFallidoEvento(id, 12, " caja.ñ ", "Stock insuficiente del producto 7.");
        // PublicarAsync solo termina correctamente tras el confirm real del broker.
        await entorno.Publicador.PublicarAsync(ruta, evento, entorno.Ct);
        VerificarMensaje(await entorno.RecibirAsync(cola), ruta, evento);
        var exchange = await entorno.LeerAsync("exchanges/%2F/saga.exchange");
        Assert.Equal("topic", exchange.GetProperty("type").GetString());
        Assert.True(exchange.GetProperty("durable").GetBoolean());
    }

    internal static void VerificarMensaje(RabbitMQ.Client.BasicGetResult recibido, string ruta, object esperado)
    {
        Assert.Equal(ruta, recibido.RoutingKey);
        Assert.Equal("saga.exchange", recibido.Exchange);
        Assert.Equal("application/json", recibido.BasicProperties.ContentType);
        Assert.Equal("utf-8", recibido.BasicProperties.ContentEncoding);
        Assert.Equal(2, recibido.BasicProperties.DeliveryMode);
        using var json = JsonDocument.Parse(recibido.Body);
        Assert.Equal(JsonValueKind.Object, json.RootElement.ValueKind);
        Assert.Equal(json.RootElement.GetProperty("mensajeId").GetString(), recibido.BasicProperties.MessageId);
        Assert.All(json.RootElement.EnumerateObject(), p => Assert.True(char.IsLower(p.Name[0])));
        Assert.True(JsonElement.DeepEquals(JsonSerializer.SerializeToElement(esperado, esperado.GetType(), EntornoRabbitMqPrueba.Json), json.RootElement));
    }

    [RabbitMqFact]
    public async Task Publicacion_obligatoria_sin_ruta_es_devuelta_por_el_broker()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        var evento = new StockDescontadoEvento(Guid.NewGuid().ToString(), 12, "caja.prueba");
        var error = await Assert.ThrowsAsync<IOException>(() => entorno.Publicador.PublicarAsync("stock.descontado", evento, entorno.Ct));
        Assert.Contains("sin enrutar", error.Message);
    }

    [RabbitMqFact]
    public async Task Conexion_cerrada_por_el_broker_se_recupera_para_la_siguiente_publicacion()
    {
        await using var entorno = await EntornoRabbitMqPrueba.CrearAsync();
        var cola = entorno.CrearCola("stock.descontado");
        using var anterior = entorno.Conexion.CrearCanal(entorno.Ct);
        await entorno.CerrarConexionProductivaAsync();
        await entorno.EsperarAsync(() => Task.FromResult(!anterior.IsOpen), "cierre de la conexión propia");
        var evento = new StockDescontadoEvento(Guid.NewGuid().ToString(), 12, "caja.ñ");
        await entorno.Publicador.PublicarAsync("stock.descontado", evento, entorno.Ct);
        VerificarMensaje(await entorno.RecibirAsync(cola), "stock.descontado", evento);
    }
}
