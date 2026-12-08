using System.Globalization;

namespace PuntoMarket.Ventas.Domain.Descuentos;

internal static class Importes
{
    private static readonly NumberFormatInfo Bolivianos = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    public static decimal Porcentaje(decimal subtotal, int porcentaje) =>
        subtotal <= decimal.Zero
            ? decimal.Zero
            : Math.Round(subtotal * porcentaje / 100m, 2, MidpointRounding.AwayFromZero);

    public static string Texto(decimal monto) => "Bs. " + monto.ToString("N2", Bolivianos);

    public static string Entero(decimal monto) => "Bs. " + monto.ToString("N0", Bolivianos);
}
