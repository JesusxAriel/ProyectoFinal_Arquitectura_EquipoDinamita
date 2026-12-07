namespace PuntoMarket.Ventas.Application.UseCases;

public sealed record LineaVentaCommand(int ProductoId, string Descripcion, int Cantidad, decimal PrecioUnitario);
