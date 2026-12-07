namespace PuntoMarket.Ventas.Application.Eventos;

public sealed record VentaConfirmadaEvento(string MensajeId, int VentaId, string Usuario, string NroComprobante, DateTime Fecha,
    ClienteEvento Cliente, IReadOnlyList<LineaConfirmadaEvento> Lineas, decimal Subtotal, decimal Descuento, decimal Total);
