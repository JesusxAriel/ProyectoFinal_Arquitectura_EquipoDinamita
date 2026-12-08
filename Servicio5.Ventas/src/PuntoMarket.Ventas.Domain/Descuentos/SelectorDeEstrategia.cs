namespace PuntoMarket.Ventas.Domain.Descuentos;

public static class SelectorDeEstrategia
{
    public static IEstrategiaDescuento Para(bool clienteEsGenerico) =>
        clienteEsGenerico ? new SinDescuento() : new DescuentoEstandar();
}
