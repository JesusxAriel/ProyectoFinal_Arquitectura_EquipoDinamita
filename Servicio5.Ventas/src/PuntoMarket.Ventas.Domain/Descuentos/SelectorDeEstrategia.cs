namespace PuntoMarket.Ventas.Domain.Descuentos;

// Descuento por volumen: depende solo del subtotal, igual para cualquier cliente.
public static class SelectorDeEstrategia
{
    public static IEstrategiaDescuento Para(decimal subtotal) => subtotal switch
    {
        >= DescuentoPreferencial.Desde => new DescuentoPreferencial(),
        >= DescuentoBasico.Desde => new DescuentoBasico(),
        _ => new SinDescuento()
    };
}
