namespace PuntoMarket.Ventas.Domain.Descuentos;

public sealed class SinDescuento : IEstrategiaDescuento
{
    public const string NombreDeLaEstrategia = "Sin descuento";

    public string Nombre => NombreDeLaEstrategia;

    public decimal CalcularDescuento(decimal subtotal) => decimal.Zero;
}
