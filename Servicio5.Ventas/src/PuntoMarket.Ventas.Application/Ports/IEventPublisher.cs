namespace PuntoMarket.Ventas.Application.Ports;

public interface IEventPublisher
{
    Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default);
}
