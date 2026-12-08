namespace PuntoMarket.Ventas.Domain.Descuentos;

public sealed record EstimacionDeDescuento(
    decimal Subtotal, int Porcentaje, decimal Monto, decimal Total, string Etiqueta, string? Pista)
{
    // «Falta poco» para el siguiente tramo.
    private const decimal MargenDePista = 50m;

    public static EstimacionDeDescuento Para(decimal subtotal)
    {
        var estrategia = SelectorDeEstrategia.Para(subtotal);
        var monto = new CalculadoraDeDescuento(estrategia).Calcular(subtotal);
        return new(subtotal, estrategia.Porcentaje, monto, subtotal - monto,
            TextoDeDescuento.Para(estrategia, monto), PistaPara(subtotal));
    }

    private static string? PistaPara(decimal subtotal)
    {
        decimal? limite = subtotal < DescuentoBasico.Desde ? DescuentoBasico.Desde
            : subtotal < DescuentoPreferencial.Desde ? DescuentoPreferencial.Desde
            : null;
        if (limite is not { } desde || desde - subtotal > MargenDePista)
            return null;

        return $"Agregue {Importes.Texto(desde - subtotal)} más para obtener {SelectorDeEstrategia.Para(desde).Porcentaje} % de descuento";
    }
}
