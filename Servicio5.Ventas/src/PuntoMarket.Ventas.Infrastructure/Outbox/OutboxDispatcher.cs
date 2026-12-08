using System.Text.Json;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PuntoMarket.Ventas.Application.Ports;

namespace PuntoMarket.Ventas.Infrastructure.Outbox;

public sealed class OutboxDispatcher(
    IOutboxRepository repositorio,
    IEventPublisher publicadorReal,
    ILogger<OutboxDispatcher> logger,
    TimeProvider? reloj = null) : BackgroundService
{
    private static readonly TimeSpan Intervalo = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan EsperaMaxima = TimeSpan.FromSeconds(60);
    private const int TamanoLote = 100;
    private readonly TimeProvider reloj = reloj ?? TimeProvider.System;
    private readonly Dictionary<long, DateTimeOffset> proximosIntentos = [];

    public static TimeSpan EsperaTras(int fallos)
    {
        var espera = Intervalo;
        for (var fallo = 1; fallo < fallos && espera < EsperaMaxima; fallo++)
            espera *= 2;

        return espera < EsperaMaxima ? espera : EsperaMaxima;
    }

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
            if (proximosIntentos.TryGetValue(mensaje.Id, out var proximo) && reloj.GetUtcNow() < proximo)
                continue;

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
                var espera = EsperaTras(mensaje.Intentos + 1);
                proximosIntentos[mensaje.Id] = reloj.GetUtcNow() + espera;
                logger.LogWarning(ex, "No se pudo publicar el mensaje de Outbox {MensajeId}. Se reintentará en {Segundos} segundos.",
                    mensaje.MensajeId, espera.TotalSeconds);
                await repositorio.RegistrarFalloAsync(mensaje.Id, ct);
                continue;
            }

            await repositorio.MarcarConfirmadoAsync(mensaje.Id, ct);
            proximosIntentos.Remove(mensaje.Id);
        }
    }
}
