namespace PuntoMarket.Ventas.Application.Dtos;

public sealed record VentaDetalleDto(int Id, string NroComprobante, DateTime Fecha, int IdCliente, string RazonSocialCliente,
    decimal Subtotal, decimal Descuento, decimal Total, string Estado, string Usuario, string? MotivoAnulacion,
    IReadOnlyList<LineaVentaDto> Lineas, string? NitCiCliente = null, string? UsuarioAnulacion = null,
    DateTime? FechaAnulacion = null, string? EtiquetaDescuento = null);
