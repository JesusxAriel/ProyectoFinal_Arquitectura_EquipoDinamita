namespace PuntoMarket.Productos.Application.Ports.Out;

public interface IEventPublisher
{
    Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default);
}
