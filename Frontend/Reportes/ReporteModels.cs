using System.Text.Json.Serialization;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Reportes;

public sealed record ComprobanteGeneradoVm(
    [property: JsonPropertyName("ventaId")] int VentaId,
    [property: JsonPropertyName("nroComprobante")] string NroComprobante);

public sealed record ResumenProductoVm(
    [property: JsonPropertyName("productoId")] int ProductoId,
    [property: JsonPropertyName("descripcion")] string Descripcion,
    [property: JsonPropertyName("unidades")] long Unidades,
    [property: JsonPropertyName("monto")] decimal Monto);

public sealed record ResumenDiaVm(
    [property: JsonPropertyName("fecha")] DateOnly Fecha,
    [property: JsonPropertyName("total")] decimal Total);

public sealed record ResumenCategoriaVm(
    [property: JsonPropertyName("categoria")] string Categoria,
    [property: JsonPropertyName("unidades")] long Unidades,
    [property: JsonPropertyName("monto")] decimal Monto);

public sealed record ResumenReportesVm(
    [property: JsonPropertyName("porProducto")] IReadOnlyList<ResumenProductoVm> PorProducto,
    [property: JsonPropertyName("porDia")] IReadOnlyList<ResumenDiaVm> PorDia,
    [property: JsonPropertyName("porCategoria")] IReadOnlyList<ResumenCategoriaVm>? PorCategoria = null,
    [property: JsonPropertyName("avisoCategorias")] string? AvisoCategorias = null);

public sealed record ListaVentasReporteVm(
    [property: JsonPropertyName("items")] IReadOnlyList<VentaResumenVm> Items,
    [property: JsonPropertyName("pagina")] int Pagina,
    [property: JsonPropertyName("tamanoPagina")] int TamanoPagina,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("totalPaginas")] int TotalPaginas,
    [property: JsonPropertyName("aviso")] string? Aviso = null);