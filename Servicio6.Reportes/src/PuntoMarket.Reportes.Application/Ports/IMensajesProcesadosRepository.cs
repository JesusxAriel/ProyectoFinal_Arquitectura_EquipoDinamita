namespace PuntoMarket.Reportes.Application.Ports;

public interface IMensajesProcesadosRepository
{
    Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct);
    Task MarcarAsync(string mensajeId, CancellationToken ct);
}
