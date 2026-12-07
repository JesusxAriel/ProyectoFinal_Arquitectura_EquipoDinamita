using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.UseCases;

public interface IAnularVenta
{
    Task<Result> EjecutarAsync(int ventaId, string motivo, string usuario, CancellationToken ct);
}
