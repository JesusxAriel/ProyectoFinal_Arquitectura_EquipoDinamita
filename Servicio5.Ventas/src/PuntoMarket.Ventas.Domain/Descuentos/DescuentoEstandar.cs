namespace PuntoMarket.Ventas.Domain.Descuentos;

public sealed class DescuentoEstandar : IEstrategiaDescuento
{
    public const string NombreDeLaEstrategia = "Descuento estándar";
    public const decimal Porcentaje = 0.05m;

    private const int DecimalesDeMoneda = 2;

    public string Nombre => NombreDeLaEstrategia;

    public decimal CalcularDescuento(decimal subtotal) =>
        subtotal <= decimal.Zero
            ? decimal.Zero
            : Math.Round(subtotal * Porcentaje, DecimalesDeMoneda, MidpointRounding.AwayFromZero);
}
