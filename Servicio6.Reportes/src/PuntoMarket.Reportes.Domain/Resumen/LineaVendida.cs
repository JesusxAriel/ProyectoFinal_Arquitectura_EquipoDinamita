namespace PuntoMarket.Reportes.Domain.Resumen;

public sealed record LineaVendida(DateTime Fecha, int ProductoId, string Descripcion, int Cantidad, decimal Subtotal);
