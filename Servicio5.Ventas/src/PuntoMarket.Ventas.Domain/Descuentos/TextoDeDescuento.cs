namespace PuntoMarket.Ventas.Domain.Descuentos;

public static class TextoDeDescuento
{
    public static string Para(IEstrategiaDescuento estrategia, decimal descuento) =>
        descuento > decimal.Zero ? $"{estrategia.Etiqueta}: − {Importes.Texto(descuento)}" : estrategia.Etiqueta;

    // La venta solo guarda los importes. Si no coinciden con la regla actual (ventas anteriores),
    // se informa el porcentaje aplicado sin atribuirlo a un tramo.
    public static string DeVenta(decimal subtotal, decimal descuento)
    {
        var estrategia = SelectorDeEstrategia.Para(subtotal);
        if (estrategia.CalcularDescuento(subtotal) == descuento)
            return Para(estrategia, descuento);

        if (descuento <= decimal.Zero || subtotal <= decimal.Zero)
            return "Sin descuento";

        var porcentaje = Math.Round(descuento * 100m / subtotal, 0, MidpointRounding.AwayFromZero);
        return $"Descuento ({porcentaje:0} %): − {Importes.Texto(descuento)}";
    }
}
