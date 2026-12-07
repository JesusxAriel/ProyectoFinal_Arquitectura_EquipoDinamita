namespace PuntoMarket.Productos.Application.Ports.Out;

public interface IMensajesProcesadosRepository
{
    Task<bool> YaProcesadoAsync(string mensajeId, CancellationToken ct);
    Task MarcarAsync(string mensajeId, CancellationToken ct);
}
