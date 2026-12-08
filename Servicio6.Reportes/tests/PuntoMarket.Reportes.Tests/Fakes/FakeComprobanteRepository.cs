using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Tests.Fakes;

public sealed class FakeComprobanteRepository : IComprobanteRepository
{
    private readonly Dictionary<int, Comprobante> _datos = new();

    public int VecesGuardado { get; private set; }
    public IReadOnlyCollection<Comprobante> Todos => _datos.Values;

    public Task GuardarAsync(Comprobante comprobante, CancellationToken ct)
    {
        VecesGuardado++;
        _datos[comprobante.VentaId] = comprobante;
        return Task.CompletedTask;
    }

    public Task<Comprobante?> ObtenerAsync(int ventaId, CancellationToken ct) =>
        Task.FromResult(_datos.GetValueOrDefault(ventaId));

    public Task RegistrarGeneracionAsync(int ventaId, string usuario, DateTime momento, CancellationToken ct)
    {
        _datos[ventaId].RegistrarGeneracion(usuario, momento);
        return Task.CompletedTask;
    }

    public Task<bool> MarcarAnuladoAsync(int ventaId, string motivo, string usuario, DateTime momento, CancellationToken ct)
    {
        if (!_datos.TryGetValue(ventaId, out var comprobante)) return Task.FromResult(false);
        comprobante.Anular(motivo, usuario, momento);
        return Task.FromResult(true);
    }
}
