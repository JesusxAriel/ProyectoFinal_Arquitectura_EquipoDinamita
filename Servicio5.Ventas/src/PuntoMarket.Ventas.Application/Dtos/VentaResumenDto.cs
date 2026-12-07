namespace PuntoMarket.Ventas.Application.Dtos;

public sealed record VentaResumenDto(int Id, string NroComprobante, DateTime Fecha, int IdCliente, string RazonSocialCliente,
    decimal Total, string Estado, string Usuario);
