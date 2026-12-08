using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Ports;

public interface IComprobanteRepository
{
    Task GuardarAsync(Comprobante comprobante, CancellationToken ct);

    Task<Comprobante?> ObtenerAsync(int ventaId, CancellationToken ct);

    Task RegistrarGeneracionAsync(int ventaId, string usuario, DateTime momento, CancellationToken ct);

    Task<bool> MarcarAnuladoAsync(int ventaId, string motivo, string usuario, DateTime momento, CancellationToken ct);
}
