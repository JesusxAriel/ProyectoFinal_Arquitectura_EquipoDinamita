using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.Ports.In;

public interface IProcesarVentaAnulada
{
    Task<Result> EjecutarAsync(VentaAnuladaEvento evento, CancellationToken ct);
}
