namespace PuntoMarket.Reportes.Application.Comprobantes;

public interface IComprobanteService
{
    /// <summary>Arma el comprobante desde la copia local. Devuelve null si la venta no existe en Reportes.</summary>
    Task<ComprobanteDto?> ObtenerAsync(int ventaId, CancellationToken cancellationToken = default);

    /// <summary>Genera (o regenera) el comprobante desde la copia local. Devuelve null si la venta no existe en Reportes.</summary>
    Task<ComprobanteGeneradoDto?> GenerarAsync(int ventaId, CancellationToken cancellationToken = default);
}
