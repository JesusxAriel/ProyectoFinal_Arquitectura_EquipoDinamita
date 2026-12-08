using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace PuntoMarket.Reportes.Application.Mensajeria;

public enum DecisionMensaje
{
    Confirmar,

    Descartar,

    Reintentar
}

public interface IDespachadorDeEventos
{
    Task<DecisionMensaje> DespacharAsync(string routingKey, ReadOnlyMemory<byte> cuerpo, CancellationToken ct);
}

public sealed class DespachadorDeEventos(IManejadorEventosVenta manejador, ILogger<DespachadorDeEventos> logger) : IDespachadorDeEventos
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<DecisionMensaje> DespacharAsync(string routingKey, ReadOnlyMemory<byte> cuerpo, CancellationToken ct)
    {
        try
        {
            ResultadoMensaje resultado;
            switch (routingKey)
            {
                case RoutingKeys.VentaConfirmada:
                    var confirmada = JsonSerializer.Deserialize<VentaConfirmadaEvento>(cuerpo.Span, Json);
                    if (confirmada is null) return Descartar(routingKey, "el cuerpo está vacío");
                    resultado = await manejador.ManejarAsync(confirmada, ct);
                    break;
                case RoutingKeys.VentaAnulada:
                    var anulada = JsonSerializer.Deserialize<VentaAnuladaEvento>(cuerpo.Span, Json);
                    if (anulada is null) return Descartar(routingKey, "el cuerpo está vacío");
                    resultado = await manejador.ManejarAsync(anulada, ct);
                    break;
                default:
                    return Descartar(routingKey, "routing key desconocida");
            }

            switch (resultado)
            {
                case ResultadoMensaje.Procesado:
                    return DecisionMensaje.Confirmar;
                case ResultadoMensaje.Duplicado:
                    logger.LogInformation("Mensaje duplicado en {RoutingKey}: se ignora.", routingKey);
                    return DecisionMensaje.Confirmar;
                case ResultadoMensaje.Pendiente:
                    logger.LogWarning("El mensaje {RoutingKey} aún no se puede aplicar (falta el comprobante). Se reintentará.", routingKey);
                    return DecisionMensaje.Reintentar;
                default:
                    return Descartar(routingKey, "los datos del evento no son válidos");
            }
        }
        catch (JsonException ex)
        {
            return Descartar(routingKey, $"JSON malformado ({ex.Message})");
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return DecisionMensaje.Reintentar;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Falló el procesamiento de {RoutingKey}. El mensaje se reencola.", routingKey);
            return DecisionMensaje.Reintentar;
        }
    }

    private DecisionMensaje Descartar(string routingKey, string motivo)
    {
        logger.LogError("Mensaje {RoutingKey} descartado: {Motivo}.", routingKey, motivo);
        return DecisionMensaje.Descartar;
    }
}
