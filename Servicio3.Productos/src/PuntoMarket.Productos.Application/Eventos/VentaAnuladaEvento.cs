namespace PuntoMarket.Productos.Application.Eventos;

public sealed record VentaAnuladaEvento(string MensajeId, int VentaId, string Usuario, string Motivo, IReadOnlyList<LineaEvento> Lineas);
