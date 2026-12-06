using PuntoMarket.Reportes.Application.Ports;

namespace PuntoMarket.Reportes.Tests.Fakes;

public sealed class FakeMensajesProcesadosRepository : IMensajesProcesadosRepository
{
    private readonly HashSet<string> _ids = new();

    public IReadOnlyCollection<string> Ids => _ids;

    public Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct) => Task.FromResult(_ids.Contains(mensajeId));

    public Task MarcarAsync(string mensajeId, CancellationToken ct)
    {
        _ids.Add(mensajeId);
        return Task.CompletedTask;
    }
}
