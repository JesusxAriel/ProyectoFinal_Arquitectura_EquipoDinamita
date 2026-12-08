using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.Ports.Consultas;

public interface IConsultaTendenciaDeVentas
{
    Task<IReadOnlyList<PuntoDeTendencia>> ConsultarAsync(CancellationToken cancelacion);
}
