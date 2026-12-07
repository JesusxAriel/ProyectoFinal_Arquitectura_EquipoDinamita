namespace PuntoMarket.Ventas.Application.Eventos;

public sealed record StockDescontadoEvento(string MensajeId, int VentaId, string Usuario);
