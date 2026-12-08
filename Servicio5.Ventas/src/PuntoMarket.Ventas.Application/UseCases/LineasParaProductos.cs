using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.UseCases;

public static class LineasParaProductos
{
    public static IReadOnlyList<LineaEvento> De(Venta venta)
    {
        ArgumentNullException.ThrowIfNull(venta);

        return venta.Lineas.Select(linea => new LineaEvento(linea.ProductoId, linea.Cantidad)).ToArray();
    }
}
