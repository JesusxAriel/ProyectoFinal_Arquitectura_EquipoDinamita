using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.Ports.Consultas;

public interface IConsultaLineasVendidas
{
    Task<IReadOnlyList<LineaVendida>> ConsultarAsync(DateTime? desdeUtc, DateTime? hastaUtcExclusivo, CancellationToken cancelacion);
}
