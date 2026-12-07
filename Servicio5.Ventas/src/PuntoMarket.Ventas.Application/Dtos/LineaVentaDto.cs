namespace PuntoMarket.Ventas.Application.Dtos;

public sealed record LineaVentaDto(int ProductoId, string Descripcion, int Cantidad, decimal PrecioUnitario, decimal Subtotal);
