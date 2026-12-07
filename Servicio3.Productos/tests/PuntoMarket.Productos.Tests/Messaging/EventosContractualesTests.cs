using System.Text.Json;
using PuntoMarket.Productos.Application.Eventos;

namespace PuntoMarket.Productos.Tests.Messaging;

public sealed class EventosContractualesTests
{
    private const string MensajeId = "A73CD2D3-8297-4CB4-8DD9-66328EBAD552";
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("venta.creada")]
    [InlineData("venta.anulada")]
    [InlineData("stock.descontado")]
    [InlineData("stock.fallido")]
    public void Serializa_exactamente_los_campos_y_valores_del_contrato_en_camelCase(string routingKey)
    {
        var (evento, esperado) = Contrato(routingKey);

        var recibido = JsonSerializer.SerializeToElement(evento, evento.GetType(), Json);

        using var documento = JsonDocument.Parse(esperado);
        Assert.True(JsonElement.DeepEquals(documento.RootElement, recibido));
        Assert.Equal(MensajeId, recibido.GetProperty("mensajeId").GetString());
        Assert.Equal(12, recibido.GetProperty("ventaId").GetInt32());
        Assert.Equal("caja.ñ", recibido.GetProperty("usuario").GetString());
        Assert.False(recibido.TryGetProperty("MensajeId", out _));
        Assert.False(recibido.TryGetProperty("VentaId", out _));
    }

    [Theory]
    [InlineData("venta.creada")]
    [InlineData("venta.anulada")]
    public void Deserializa_las_ventas_contractuales_sin_alterar_identificadores_usuario_o_lineas(string routingKey)
    {
        // JSON escrito explícitamente, independiente del resultado del serializador.
        var json = Contrato(routingKey).Json;
        IReadOnlyList<LineaEvento> lineas;
        if (routingKey == "venta.creada")
        {
            var evento = JsonSerializer.Deserialize<VentaCreadaEvento>(json, Json)!;
            Assert.Equal(MensajeId, evento.MensajeId);
            Assert.Equal(12, evento.VentaId);
            Assert.Equal("caja.ñ", evento.Usuario);
            lineas = evento.Lineas;
        }
        else
        {
            var evento = JsonSerializer.Deserialize<VentaAnuladaEvento>(json, Json)!;
            Assert.Equal(MensajeId, evento.MensajeId);
            Assert.Equal(12, evento.VentaId);
            Assert.Equal("caja.ñ", evento.Usuario);
            Assert.Equal("Error de digitación.", evento.Motivo);
            lineas = evento.Lineas;
        }
        Assert.Collection(lineas,
            linea => Assert.Equal(new LineaEvento(3, 2), linea),
            linea => Assert.Equal(new LineaEvento(7, 1), linea));
    }

    private static (object Evento, string Json) Contrato(string routingKey) => routingKey switch
    {
        "venta.creada" => (new VentaCreadaEvento(MensajeId, 12, "caja.ñ", [new LineaEvento(3, 2), new LineaEvento(7, 1)]),
            $$"""{"mensajeId":"{{MensajeId}}","ventaId":12,"usuario":"caja.ñ","lineas":[{"productoId":3,"cantidad":2},{"productoId":7,"cantidad":1}]}"""),
        "venta.anulada" => (new VentaAnuladaEvento(MensajeId, 12, "caja.ñ", "Error de digitación.", [new LineaEvento(3, 2), new LineaEvento(7, 1)]),
            $$"""{"mensajeId":"{{MensajeId}}","ventaId":12,"usuario":"caja.ñ","motivo":"Error de digitación.","lineas":[{"productoId":3,"cantidad":2},{"productoId":7,"cantidad":1}]}"""),
        "stock.descontado" => (new StockDescontadoEvento(MensajeId, 12, "caja.ñ"),
            $$"""{"mensajeId":"{{MensajeId}}","ventaId":12,"usuario":"caja.ñ"}"""),
        "stock.fallido" => (new StockFallidoEvento(MensajeId, 12, "caja.ñ", "Stock insuficiente del producto 7."),
            $$"""{"mensajeId":"{{MensajeId}}","ventaId":12,"usuario":"caja.ñ","motivo":"Stock insuficiente del producto 7."}"""),
        _ => throw new ArgumentOutOfRangeException(nameof(routingKey))
    };
}
