namespace PuntoMarket.Productos.Application.Eventos;

public sealed record VentaCreadaEvento(string MensajeId, int VentaId, string Usuario, IReadOnlyList<LineaEvento> Lineas);
