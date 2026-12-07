namespace PuntoMarket.Reportes.Application.Comprobantes;

public sealed record LineaComprobanteDto(
    int Cantidad,
    string Descripcion,
    decimal PrecioUnitario,
    decimal Importe);

/// <summary>Datos listos para imprimir. La fecha ya está en hora de Bolivia.</summary>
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
    string UsuarioVenta);

/// <summary>Respuesta de POST /api/reportes/comprobantes/{ventaId}.</summary>
public sealed record ComprobanteGeneradoDto(int VentaId, string NroComprobante);
