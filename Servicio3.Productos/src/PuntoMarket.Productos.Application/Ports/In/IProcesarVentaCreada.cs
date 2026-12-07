using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.Ports.In;

public interface IProcesarVentaCreada
{
    Task<Result> EjecutarAsync(VentaCreadaEvento evento, CancellationToken ct);
}
