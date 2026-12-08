using System.Text.Json;
using PuntoMarket.Ventas.Application.Ports;

namespace PuntoMarket.Ventas.Infrastructure.Outbox;

public sealed class OutboxEventPublisher(IOutboxRepository repositorio, AvisoDeOutbox? aviso = null) : IEventPublisher
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);

    public async Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(routingKey);
        ArgumentNullException.ThrowIfNull(evento);

        var payload = JsonSerializer.Serialize(evento, evento.GetType(), OpcionesJson);
        using var documento = JsonDocument.Parse(payload);
        if (documento.RootElement.ValueKind != JsonValueKind.Object
            || !documento.RootElement.TryGetProperty("mensajeId", out var mensajeIdJson)
            || mensajeIdJson.ValueKind != JsonValueKind.String
            || !Guid.TryParse(mensajeIdJson.GetString(), out _))
        {
            throw new ArgumentException("El evento debe incluir un mensajeId válido.", nameof(evento));
        }

        await repositorio.GuardarAsync(mensajeIdJson.GetString()!, routingKey, payload, ct);
        aviso?.Marcar();
    }
}
