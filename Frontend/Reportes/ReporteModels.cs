using System.Text.Json.Serialization;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Reportes;

public sealed record ComprobanteGeneradoVm(
    [property: JsonPropertyName("ventaId")] int VentaId,
    [property: JsonPropertyName("nroComprobante")] string NroComprobante);

public sealed record FilaCategoriaVm(
    [property: JsonPropertyName("categoria")] string Categoria,
    [property: JsonPropertyName("unidades")] long Unidades,
    [property: JsonPropertyName("monto")] decimal Monto,
    [property: JsonPropertyName("porcentaje")] decimal Porcentaje);

public sealed record PuntoSemanalVm(
    [property: JsonPropertyName("semana")] DateOnly Semana,
    [property: JsonPropertyName("monto")] decimal Monto);

public sealed record ProductoVendidoVm(
    [property: JsonPropertyName("producto")] string Producto,
    [property: JsonPropertyName("categoria")] string Categoria,
    [property: JsonPropertyName("unidades")] long Unidades,
    [property: JsonPropertyName("monto")] decimal Monto);

public sealed record VentasPorCategoriaVm(
    [property: JsonPropertyName("montoTotal")] decimal MontoTotal,
    [property: JsonPropertyName("unidades")] long Unidades,
    [property: JsonPropertyName("categorias")] IReadOnlyList<FilaCategoriaVm> Categorias,
    [property: JsonPropertyName("semanas")] IReadOnlyList<PuntoSemanalVm> Semanas,
    [property: JsonPropertyName("topProductos")] IReadOnlyList<ProductoVendidoVm> TopProductos,
    [property: JsonPropertyName("categoriasDisponibles")] IReadOnlyList<string> CategoriasDisponibles,
    [property: JsonPropertyName("categoriaLider")] string? CategoriaLider = null);

public sealed record FiltroListaVentas(
    string? Desde, string? Hasta, string Estado, int? ClienteId, string OrdenarPor, bool Descendente)
{
    public string Consulta() => ConsultaUrl.De(
        ("ordenarPor", OrdenarPor), ("descendente", Descendente ? "true" : "false"), ("desde", Desde), ("hasta", Hasta),
        ("estado", Estado), ("clienteId", ClienteId?.ToString()));
}

public sealed record FiltroVentasPorCategoria(string? Desde, string? Hasta, string? Categoria, string? Primeras)
{
    public string Consulta() => ConsultaUrl.De(
        ("desde", Desde), ("hasta", Hasta), ("categoria", Categoria), ("primeras", Primeras));
}

internal static class ConsultaUrl
{
    public static string De(params (string Nombre, string? Valor)[] parametros) => string.Join('&', parametros
        .Where(p => !string.IsNullOrWhiteSpace(p.Valor))
        .Select(p => $"{p.Nombre}={Uri.EscapeDataString(p.Valor!)}"));
}

public sealed record PdfReporte(byte[] Contenido, string Nombre);

public sealed record TotalesVentasVm(
    [property: JsonPropertyName("confirmadas")] int Confirmadas,
    [property: JsonPropertyName("montoTotal")] decimal MontoTotal,
    [property: JsonPropertyName("promedio")] decimal Promedio,
    [property: JsonPropertyName("ventaMasAlta")] decimal VentaMasAlta,
    [property: JsonPropertyName("anuladas")] int Anuladas);

public sealed record ListaVentasReporteVm(
    [property: JsonPropertyName("items")] IReadOnlyList<VentaResumenVm> Items,
    [property: JsonPropertyName("pagina")] int Pagina,
    [property: JsonPropertyName("tamanoPagina")] int TamanoPagina,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("totalPaginas")] int TotalPaginas,
    [property: JsonPropertyName("aviso")] string? Aviso = null,
    [property: JsonPropertyName("totales")] TotalesVentasVm? Totales = null);