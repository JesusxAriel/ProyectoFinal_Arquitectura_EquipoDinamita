namespace PuntoMarket.Reportes.Application.Comprobantes;

public interface IComprobanteService
{
    Task<ComprobanteDto?> ObtenerAsync(int ventaId, CancellationToken cancellationToken = default);

    Task<ComprobanteGeneradoDto?> GenerarAsync(int ventaId, string usuario, CancellationToken cancellationToken = default);
}
