using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.Ports.Consultas;

/// <summary>Lee de la tabla local Comprobante (solo CONFIRMADA).</summary>
public interface IConsultaTendenciaDeVentas
{
    /// <summary>Total por día en hora de Bolivia, ordenado por fecha ascendente. Solo incluye días con ventas.</summary>
    Task<IReadOnlyList<PuntoDeTendencia>> ConsultarAsync(CancellationToken cancelacion);
}
