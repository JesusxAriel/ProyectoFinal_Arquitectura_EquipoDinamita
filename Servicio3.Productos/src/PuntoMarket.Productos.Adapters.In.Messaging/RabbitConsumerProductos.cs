using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Domain;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PuntoMarket.Productos.Adapters.In.Messaging;

/// <summary>Recibe las ventas y delega cada entrega a un procesador de Application.</summary>
/// <remarks>
/// No reintenta el procesamiento: un fallo puede haber dejado efectos parciales en el stock.
/// Los rechazos no se reencolan; sin DLX configurado, RabbitMQ puede descartar esos mensajes.
/// Cancelar o perder una confirmación puede provocar redelivery al cerrar el canal.
/// La consulta y el registro de mensajes procesados no garantizan atomicidad ni efectos únicos.
/// </remarks>
public sealed class RabbitConsumerProductos : BackgroundService
{
    private const string Cola = "productos.queue";
    private const int FallosDeConexionMaximos = 5;
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);
    private readonly Func<CancellationToken, IModel> crearCanal;
    private readonly RabbitMqOpciones opciones;
    private readonly IServiceScopeFactory scopes;
    private readonly ILogger<RabbitConsumerProductos> logger;
    private readonly Func<TimeSpan, CancellationToken, Task> esperar;

    public RabbitConsumerProductos(ConexionRabbitMq conexion, RabbitMqOpciones opciones,
        IServiceScopeFactory scopes, ILogger<RabbitConsumerProductos> logger)
        : this(conexion is null ? throw new ArgumentNullException(nameof(conexion)) : conexion.CrearCanal,
            opciones, scopes, logger, Task.Delay)
    {
    }

    internal RabbitConsumerProductos(Func<CancellationToken, IModel> crearCanal, RabbitMqOpciones opciones,
        IServiceScopeFactory scopes, ILogger<RabbitConsumerProductos> logger,
        Func<TimeSpan, CancellationToken, Task> esperar)
    {
        ArgumentNullException.ThrowIfNull(crearCanal);
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(scopes);
        ArgumentNullException.ThrowIfNull(logger);
        ArgumentNullException.ThrowIfNull(esperar);
        this.crearCanal = crearCanal;
        this.opciones = opciones;
        this.scopes = scopes;
        this.logger = logger;
        this.esperar = esperar;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var fallos = 0;
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumirSesionAsync(() => fallos = 0, stoppingToken);
                throw new IOException("La suscripción de Productos se cerró.");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("El consumidor de Productos terminó durante el cierre ({TipoError}).", ex.GetType().Name);
                    return;
                }
                logger.LogError("Se perdió o no pudo establecerse la suscripción de Productos ({TipoError}). Intento {Intento}/{Maximo}.",
                    ex.GetType().Name, ++fallos, FallosDeConexionMaximos);
                if (fallos >= FallosDeConexionMaximos)
                    throw new InvalidOperationException("Se agotaron los intentos de recuperación del consumidor de Productos.");
                try
                {
                    await esperar(TimeSpan.FromSeconds(3), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }

    private async Task ConsumirSesionAsync(Action alSuscribir, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        using var canal = crearCanal(ct);
        canal.ExchangeDeclare(opciones.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, arguments: null);
        canal.QueueDeclare(Cola, durable: true, exclusive: false, autoDelete: false, arguments: null);
        canal.QueueBind(Cola, opciones.Exchange, "venta.creada", arguments: null);
        canal.QueueBind(Cola, opciones.Exchange, "venta.anulada", arguments: null);
        canal.BasicQos(0, 1, global: false);

        var pendientes = Channel.CreateUnbounded<Entrega>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
        var consumidor = new EventingBasicConsumer(canal);
        // Body solo es válido durante el callback de RabbitMQ.Client.
        void Recibir(object? sender, BasicDeliverEventArgs args) =>
            pendientes.Writer.TryWrite(new Entrega(args.DeliveryTag, args.RoutingKey, args.Body.ToArray()));
        void Cerrar(object? sender, ShutdownEventArgs args) => pendientes.Writer.TryComplete();
        void Cancelar(object? sender, ConsumerEventArgs args) => pendientes.Writer.TryComplete();

        consumidor.Received += Recibir;
        consumidor.ConsumerCancelled += Cancelar;
        canal.ModelShutdown += Cerrar;
        string? suscripcion = null;
        try
        {
            ct.ThrowIfCancellationRequested();
            suscripcion = canal.BasicConsume(Cola, autoAck: false, consumidor);
            alSuscribir();
            logger.LogInformation("Consumidor de Productos suscrito a {Cola} con confirmación manual y prefetch 1.", Cola);
            while (await pendientes.Reader.WaitToReadAsync(ct))
            {
                while (pendientes.Reader.TryRead(out var entrega))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!canal.IsOpen) throw new IOException("El canal de Productos se cerró antes de procesar la entrega.");
                    await ProcesarAsync(canal, entrega, ct);
                }
            }
        }
        finally
        {
            consumidor.Received -= Recibir;
            consumidor.ConsumerCancelled -= Cancelar;
            canal.ModelShutdown -= Cerrar;
            pendientes.Writer.TryComplete();
            if (suscripcion is not null && canal.IsOpen)
            {
                try { canal.BasicCancel(suscripcion); }
                catch (Exception ex)
                {
                    logger.LogWarning("No se pudo cancelar la suscripción de Productos antes de liberar el canal ({TipoError}).", ex.GetType().Name);
                }
            }
        }
    }

    private async Task ProcesarAsync(IModel canal, Entrega entrega, CancellationToken ct)
    {
        object evento;
        try
        {
            evento = Deserializar(entrega);
        }
        catch (JsonException)
        {
            logger.LogWarning("Se rechazó una entrega de Productos con routing key desconocida, JSON malformado o evento nulo.");
            ct.ThrowIfCancellationRequested();
            canal.BasicNack(entrega.Etiqueta, multiple: false, requeue: false);
            return;
        }

        Result resultado;
        try
        {
            ct.ThrowIfCancellationRequested();
            // La validación contractual y los efectos de negocio pertenecen a Application.
            // DisposeAsync debe completarse antes de decidir el ACK o NACK.
            await using var alcance = scopes.CreateAsyncScope();
            resultado = evento switch
            {
                VentaCreadaEvento creada => await alcance.ServiceProvider.GetRequiredService<IProcesarVentaCreada>().EjecutarAsync(creada, ct),
                VentaAnuladaEvento anulada => await alcance.ServiceProvider.GetRequiredService<IProcesarVentaAnulada>().EjecutarAsync(anulada, ct),
                _ => throw new InvalidOperationException("Tipo de evento de venta no admitido.")
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // El cierre del canal puede causar redelivery; no conocemos el resultado de negocio.
            throw;
        }
        catch (Exception ex)
        {
            ct.ThrowIfCancellationRequested();
            logger.LogError("Falló el procesamiento de una entrega de Productos ({TipoError}). Se rechazará sin reencolar ni reintentar la operación.", ex.GetType().Name);
            canal.BasicNack(entrega.Etiqueta, multiple: false, requeue: false);
            return;
        }

        ct.ThrowIfCancellationRequested();
        // Fallar al confirmar recupera la suscripción; nunca repite aquí el caso de uso.
        if (resultado.IsSuccess)
        {
            canal.BasicAck(entrega.Etiqueta, multiple: false);
            return;
        }

        if (resultado.Error.Type == ErrorType.Validation &&
            resultado.Error.Code is "Evento.VentaCreadaInvalida" or "Evento.VentaAnuladaInvalida")
            logger.LogWarning("Application rechazó un evento de venta con datos contractuales inválidos. No se reencolará.");
        else
            logger.LogError("Application no completó el procesamiento de la entrega de Productos ({TipoError}). No se reencolará ni reintentará la operación.", resultado.Error.Type);
        canal.BasicNack(entrega.Etiqueta, multiple: false, requeue: false);
    }

    private static object Deserializar(Entrega entrega) => entrega.RoutingKey switch
    {
        "venta.creada" => JsonSerializer.Deserialize<VentaCreadaEvento>(entrega.Cuerpo, OpcionesJson)
            ?? throw new JsonException("El evento de venta creada es nulo."),
        "venta.anulada" => JsonSerializer.Deserialize<VentaAnuladaEvento>(entrega.Cuerpo, OpcionesJson)
            ?? throw new JsonException("El evento de venta anulada es nulo."),
        _ => throw new JsonException("La routing key no corresponde a Productos.")
    };

    private sealed record Entrega(ulong Etiqueta, string RoutingKey, byte[] Cuerpo);
}
