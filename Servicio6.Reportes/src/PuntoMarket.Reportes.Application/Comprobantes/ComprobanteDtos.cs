namespace PuntoMarket.Reportes.Application.Comprobantes;

public sealed record LineaComprobanteDto(
    int Cantidad,
    string Descripcion,
    decimal PrecioUnitario,
    decimal Importe);

public sealed record ComprobanteDto(
    int VentaId,
    string NroComprobante,
    DateTime FechaVenta,
    string NitCiCliente,
    string RazonSocialCliente,
    bool EstaAnulada,
    string? MotivoAnulacion,
    IReadOnlyList<LineaComprobanteDto> Lineas,
    decimal Subtotal,
    decimal Descuento,
    decimal Total,
    string TotalEnLetras,
    string UsuarioVenta,
    string GeneradoPor,
    DateTime GeneradoEn,
    string? EtiquetaDescuento = null);

public sealed record ComprobanteGeneradoDto(int VentaId, string NroComprobante);
