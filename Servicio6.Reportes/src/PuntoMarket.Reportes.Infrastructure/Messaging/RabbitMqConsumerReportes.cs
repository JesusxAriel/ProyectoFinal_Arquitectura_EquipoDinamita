using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PuntoMarket.Reportes.Application.Mensajeria;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PuntoMarket.Reportes.Infrastructure.Messaging;

/// <summary>
/// Consumidor de la saga: declara el exchange topic durable <c>saga.exchange</c>, la cola durable
/// <c>reportes.queue</c> y la enlaza a <c>venta.confirmada</c> y <c>venta.anulada</c>.
/// Usa autoAck:false: BasicAck al terminar, BasicNack si falla (reencolando si el fallo es temporal).
/// Si RabbitMQ aún no responde al arrancar, reintenta sin tumbar el servicio; después la conexión
/// se recupera sola (AutomaticRecoveryEnabled).
/// </summary>
public sealed class RabbitMqConsumerReportes(
    IOptions<RabbitMqOpciones> opciones,
    IServiceScopeFactory scopes,
    ILogger<RabbitMqConsumerReportes> logger) : BackgroundService
{
    private static readonly string[] RoutingKeys = [Application.Mensajeria.RoutingKeys.VentaConfirmada, Application.Mensajeria.RoutingKeys.VentaAnulada];

    private readonly RabbitMqOpciones _config = opciones.Value;
    private IConnection? _conexion;
    private IModel? _canal;
    private CancellationToken _detencion;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _detencion = stoppingToken;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                Conectar();
                logger.LogInformation("Consumidor de Reportes escuchando la cola {Cola}.", _config.Queue);
                return;
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "RabbitMQ aún no responde en {Host}. Reintentando en {Segundos} s.", _config.Host, _config.ReconexionSegundos);
                Cerrar();
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(_config.ReconexionSegundos), stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
    }

    private void Conectar()
    {
        var fabrica = new ConnectionFactory
        {
            HostName = _config.Host,
            Port = _config.Port,
            UserName = _config.User,
            Password = _config.Password,
            DispatchConsumersAsync = true,
            AutomaticRecoveryEnabled = true,
            TopologyRecoveryEnabled = true,
            NetworkRecoveryInterval = TimeSpan.FromSeconds(_config.ReconexionSegundos)
        };

        _conexion = fabrica.CreateConnection("reportes-ms");
        _canal = _conexion.CreateModel();

        _canal.ExchangeDeclare(_config.Exchange, ExchangeType.Topic, durable: true);
        _canal.QueueDeclare(_config.Queue, durable: true, exclusive: false, autoDelete: false);
        foreach (var clave in RoutingKeys) _canal.QueueBind(_config.Queue, _config.Exchange, clave);

        // Un mensaje a la vez: conserva el orden (confirmada antes que anulada) y sirve de espera al reintentar.
        _canal.BasicQos(0, 1, false);

        var consumidor = new AsyncEventingBasicConsumer(_canal);
        consumidor.Received += AlRecibirAsync;
        _canal.BasicConsume(_config.Queue, autoAck: false, consumidor);
    }

    private async Task AlRecibirAsync(object remitente, BasicDeliverEventArgs mensaje)
    {
        var canal = ((AsyncEventingBasicConsumer)remitente).Model;
        var decision = DecisionMensaje.Reintentar;
        try
        {
            using var ambito = scopes.CreateScope();
            var despachador = ambito.ServiceProvider.GetRequiredService<IDespachadorDeEventos>();
            decision = await despachador.DespacharAsync(mensaje.RoutingKey, mensaje.Body, _detencion);

            if (decision == DecisionMensaje.Reintentar)
                await Task.Delay(TimeSpan.FromSeconds(_config.ReintentoSegundos), _detencion);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error inesperado al procesar {RoutingKey}. El mensaje se reencola.", mensaje.RoutingKey);
            decision = DecisionMensaje.Reintentar;
        }

        try
        {
            switch (decision)
            {
                case DecisionMensaje.Confirmar:
                    canal.BasicAck(mensaje.DeliveryTag, multiple: false);
                    break;
                case DecisionMensaje.Descartar:
                    canal.BasicNack(mensaje.DeliveryTag, multiple: false, requeue: false);
                    break;
                default:
                    canal.BasicNack(mensaje.DeliveryTag, multiple: false, requeue: true);
                    break;
            }
        }
        catch (Exception ex)
        {
            // Canal cerrado (por ejemplo, durante un apagado): RabbitMQ reentrega el mensaje sin Ack.
            logger.LogWarning(ex, "No se pudo confirmar o rechazar el mensaje {Etiqueta}; RabbitMQ lo reentregará.", mensaje.DeliveryTag);
        }
    }

    private void Cerrar()
    {
        try { _canal?.Dispose(); } catch { /* ya cerrado */ }
        try { _conexion?.Dispose(); } catch { /* ya cerrado */ }
        _canal = null;
        _conexion = null;
    }

    public override void Dispose()
    {
        Cerrar();
        base.Dispose();
    }
}
