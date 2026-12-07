using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Application.Ports;

public interface IClientesClient
{
    Task<Result<ClienteInfo>> ObtenerActivoAsync(int clienteId, CancellationToken ct);
}
