namespace PuntoMarket.Reportes.Application.Mensajeria;

public static class RoutingKeys
{
    public const string VentaConfirmada = "venta.confirmada";
    public const string VentaAnulada = "venta.anulada";
}

public sealed record LineaEvento(int ProductoId, int Cantidad);

public sealed record ClienteEvento(int Id, string NitCi, string RazonSocial);

public sealed record LineaConfirmadaEvento(int ProductoId, string Descripcion, int Cantidad, decimal PrecioUnitario, decimal Subtotal);

public sealed record VentaConfirmadaEvento(string MensajeId, int VentaId, string Usuario, string NroComprobante, DateTime Fecha,
    ClienteEvento Cliente, IReadOnlyList<LineaConfirmadaEvento> Lineas, decimal Subtotal, decimal Descuento, decimal Total);

public sealed record VentaAnuladaEvento(string MensajeId, int VentaId, string Usuario, string Motivo, IReadOnlyList<LineaEvento> Lineas);
