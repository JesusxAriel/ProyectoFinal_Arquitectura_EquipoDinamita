namespace PuntoMarket.Ventas.Domain;

public sealed record NuevaLineaVenta(int ProductoId, string? Descripcion, int Cantidad, decimal PrecioUnitario);
