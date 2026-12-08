using System.Text.Json.Serialization;

namespace PuntoMarket.Frontend.Ventas;

public sealed record LineaNuevaVentaVm(
    [property: JsonPropertyName("productoId")] int ProductoId,
    [property: JsonPropertyName("descripcion")] string Descripcion,
    [property: JsonPropertyName("cantidad")] int Cantidad,
    [property: JsonPropertyName("precioUnitario")] decimal PrecioUnitario);

public sealed record CrearVentaVm(
    [property: JsonPropertyName("idCliente")] int IdCliente,
    [property: JsonPropertyName("lineas")] IReadOnlyList<LineaNuevaVentaVm> Lineas);

public sealed record VentaCreadaVm(
    [property: JsonPropertyName("ventaId")] int VentaId,
    [property: JsonPropertyName("nroComprobante")] string NroComprobante,
    [property: JsonPropertyName("estado")] string Estado);

public sealed record VentaResumenVm(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("nroComprobante")] string NroComprobante,
    [property: JsonPropertyName("fecha")] DateTime Fecha,
    [property: JsonPropertyName("idCliente")] int IdCliente,
    [property: JsonPropertyName("razonSocialCliente")] string RazonSocialCliente,
    [property: JsonPropertyName("total")] decimal Total,
    [property: JsonPropertyName("estado")] string Estado,
    [property: JsonPropertyName("usuario")] string Usuario,
    [property: JsonPropertyName("nitCiCliente")] string? NitCiCliente = null);

public sealed record LineaVentaDetalleVm(
    [property: JsonPropertyName("productoId")] int ProductoId,
    [property: JsonPropertyName("descripcion")] string Descripcion,
    [property: JsonPropertyName("cantidad")] int Cantidad,
    [property: JsonPropertyName("precioUnitario")] decimal PrecioUnitario,
    [property: JsonPropertyName("subtotal")] decimal Subtotal);

public sealed record VentaDetalleVm(
    [property: JsonPropertyName("id")] int Id,
    [property: JsonPropertyName("nroComprobante")] string NroComprobante,
    [property: JsonPropertyName("fecha")] DateTime Fecha,
    [property: JsonPropertyName("idCliente")] int IdCliente,
    [property: JsonPropertyName("razonSocialCliente")] string RazonSocialCliente,
    [property: JsonPropertyName("subtotal")] decimal Subtotal,
    [property: JsonPropertyName("descuento")] decimal Descuento,
    [property: JsonPropertyName("total")] decimal Total,
    [property: JsonPropertyName("estado")] string Estado,
    [property: JsonPropertyName("usuario")] string Usuario,
    [property: JsonPropertyName("motivoAnulacion")] string? MotivoAnulacion,
    [property: JsonPropertyName("lineas")] IReadOnlyList<LineaVentaDetalleVm> Lineas,
    [property: JsonPropertyName("nitCiCliente")] string? NitCiCliente = null,
    [property: JsonPropertyName("usuarioAnulacion")] string? UsuarioAnulacion = null,
    [property: JsonPropertyName("fechaAnulacion")] DateTime? FechaAnulacion = null,
    [property: JsonPropertyName("etiquetaDescuento")] string? EtiquetaDescuento = null);

public sealed record DescuentoEstimadoVm(
    [property: JsonPropertyName("subtotal")] decimal Subtotal,
    [property: JsonPropertyName("porcentaje")] int Porcentaje,
    [property: JsonPropertyName("monto")] decimal Monto,
    [property: JsonPropertyName("total")] decimal Total,
    [property: JsonPropertyName("etiqueta")] string Etiqueta,
    [property: JsonPropertyName("pista")] string? Pista);

public sealed record PaginaVentasVm(
    [property: JsonPropertyName("items")] IReadOnlyList<VentaResumenVm> Items,
    [property: JsonPropertyName("pagina")] int Pagina,
    [property: JsonPropertyName("tamanoPagina")] int TamanoPagina,
    [property: JsonPropertyName("total")] long Total,
    [property: JsonPropertyName("totalPaginas")] int TotalPaginas);

public sealed record AnularVentaVm(
    [property: JsonPropertyName("motivo")] string Motivo);

public sealed record VentaAnuladaVm(
    [property: JsonPropertyName("ventaId")] int VentaId,
    [property: JsonPropertyName("estado")] string Estado);