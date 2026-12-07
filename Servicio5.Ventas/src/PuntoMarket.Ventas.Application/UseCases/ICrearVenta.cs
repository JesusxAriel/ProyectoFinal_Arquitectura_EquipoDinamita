using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.UseCases;

public interface ICrearVenta
{
    Task<Result<VentaCreadaDto>> EjecutarAsync(CrearVentaCommand comando, string usuario, CancellationToken ct);
}
