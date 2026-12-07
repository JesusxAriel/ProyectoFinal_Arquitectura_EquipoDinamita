using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Ports;

public interface IComprobanteRepository
{
    /// <summary>Guarda el comprobante con sus líneas en una transacción. Si ya existe la venta, lo reemplaza (idempotente).</summary>
    Task GuardarAsync(Comprobante comprobante, CancellationToken ct);

    Task<Comprobante?> ObtenerAsync(int ventaId, CancellationToken ct);

    /// <summary>Marca el comprobante como ANULADO. Devuelve false si la venta no existe en Reportes.</summary>
    Task<bool> MarcarAnuladoAsync(int ventaId, string motivo, CancellationToken ct);
}
