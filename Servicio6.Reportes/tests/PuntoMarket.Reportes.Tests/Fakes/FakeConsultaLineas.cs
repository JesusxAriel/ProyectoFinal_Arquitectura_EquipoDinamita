using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Tests.Fakes;

public sealed class FakeConsultaLineas : IConsultaLineasVendidas
{
    public List<LineaVendida> Lineas { get; } = [];

    public Task<IReadOnlyList<LineaVendida>> ConsultarAsync(
        DateTime? desdeUtc, DateTime? hastaUtcExclusivo, CancellationToken cancelacion) =>
        Task.FromResult<IReadOnlyList<LineaVendida>>(Lineas
            .Where(l => (desdeUtc is null || l.Fecha >= desdeUtc) && (hastaUtcExclusivo is null || l.Fecha < hastaUtcExclusivo))
            .ToList());
}
