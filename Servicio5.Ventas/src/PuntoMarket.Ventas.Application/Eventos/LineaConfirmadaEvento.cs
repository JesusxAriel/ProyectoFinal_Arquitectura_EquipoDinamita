namespace PuntoMarket.Ventas.Application.Eventos;

public sealed record LineaConfirmadaEvento(int ProductoId, string Descripcion, int Cantidad, decimal PrecioUnitario, decimal Subtotal);
