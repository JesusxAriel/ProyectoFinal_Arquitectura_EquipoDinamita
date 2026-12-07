namespace PuntoMarket.Ventas.Application.Eventos;

public sealed record StockFallidoEvento(string MensajeId, int VentaId, string Usuario, string Motivo);
