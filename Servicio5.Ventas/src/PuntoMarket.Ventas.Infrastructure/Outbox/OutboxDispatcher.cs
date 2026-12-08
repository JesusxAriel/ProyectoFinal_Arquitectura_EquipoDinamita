using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PuntoMarket.Ventas.Application.Ports;

namespace PuntoMarket.Ventas.Infrastructure.Outbox;

public sealed class OutboxDispatcher(
    IOutboxRepository repositorio,
    IEventPublisher publicadorReal,
    ILogger<OutboxDispatcher> logger) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(2);
    private const int TamanoLote = 100;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcesarPendientesAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            // Un fallo de la base (leer o marcar mensajes) no debe detener ventas-ms: una excepción que escape
            // de un BackgroundService apaga todo el host. Lo pendiente se vuelve a intentar en el siguiente ciclo.
            catch (Exception ex)
            {
                logger.LogError(ex, "No se pudo procesar el Outbox. Se reintentará en {Segundos} segundos.", Intervalo.TotalSeconds);
            }

            await Task.Delay(Intervalo, stoppingToken);
        }
    }

    public async Task ProcesarPendientesAsync(CancellationToken ct = default)
    {
        var mensajes = await repositorio.ObtenerPendientesAsync(TamanoLote, ct);
        foreach (var mensaje in mensajes)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                using var documento = JsonDocument.Parse(mensaje.Payload);
                await publicadorReal.PublicarAsync(mensaje.RoutingKey, documento.RootElement.Clone(), ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "No se pudo publicar el mensaje de Outbox {MensajeId}.", mensaje.MensajeId);
                await repositorio.MarcarFallidoAsync(mensaje.Id, ct);
                continue;
            }

            await repositorio.MarcarConfirmadoAsync(mensaje.Id, ct);
        }
    }
}
