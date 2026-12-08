namespace PuntoMarket.Ventas.Infrastructure.Outbox;

public sealed record OutboxMensaje(
    long Id,
    string MensajeId,
    string RoutingKey,
    string Payload,
    int Intentos);

public interface IOutboxRepository
{
    Task GuardarAsync(string mensajeId, string routingKey, string payload, CancellationToken ct = default);
    Task<IReadOnlyList<OutboxMensaje>> ObtenerPendientesAsync(int maximo, CancellationToken ct = default);
    Task MarcarConfirmadoAsync(long id, CancellationToken ct = default);
    Task RegistrarFalloAsync(long id, CancellationToken ct = default);
}
