using System.Net.Sockets;
using System.Text.Json;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Eventos;
using PuntoMarket.Ventas.Application.UseCases;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;

namespace PuntoMarket.Ventas.Infrastructure.Messaging;

/// <summary>Recibe los resultados de stock y delega su procesamiento a los casos de uso oficiales.</summary>
/// <remarks>
/// Los casos de uso deben consultar y registrar la idempotencia junto con sus efectos de negocio.
/// Este consumidor no marca mensajes ni garantiza procesamiento exactamente una vez.
/// </remarks>
public sealed class RabbitConsumerVentas : BackgroundService
{
    private const string Cola = "ventas.queue";
    private const int IntentosPorMensaje = 3;
    private const int FallosDeConexionMaximos = 5;
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);
    private readonly Func<CancellationToken, IModel> crearCanal;
    private readonly RabbitMqOpciones opciones;
    private readonly IServiceScopeFactory scopes;
    private readonly ILogger<RabbitConsumerVentas> logger;
    private readonly Func<TimeSpan, CancellationToken, Task> esperar;

    public RabbitConsumerVentas(ConexionRabbitMq conexion, RabbitMqOpciones opciones,
        IServiceScopeFactory scopes, ILogger<RabbitConsumerVentas> logger)
        : this(conexion is null ? throw new ArgumentNullException(nameof(conexion)) : conexion.CrearCanal,
            opciones, scopes, logger, Task.Delay)
    {
    }

    internal RabbitConsumerVentas(Func<CancellationToken, IModel> crearCanal, RabbitMqOpciones opciones,
        IServiceScopeFactory scopes, ILogger<RabbitConsumerVentas> logger,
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
                throw new IOException("La suscripción de Ventas se cerró.");
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                if (stoppingToken.IsCancellationRequested)
                {
                    logger.LogWarning("El consumidor de Ventas terminó durante el cierre ({TipoError}).", ex.GetType().Name);
                    return;
                }
                logger.LogError("Se perdió o no pudo establecerse la suscripción de Ventas ({TipoError}). Intento {Intento}/{Maximo}.",
                    ex.GetType().Name, ++fallos, FallosDeConexionMaximos);
                if (fallos >= FallosDeConexionMaximos)
                    throw new InvalidOperationException("Se agotaron los intentos de recuperación del consumidor de Ventas.");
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
        canal.QueueBind(Cola, opciones.Exchange, "stock.descontado", arguments: null);
        canal.QueueBind(Cola, opciones.Exchange, "stock.fallido", arguments: null);
        canal.BasicQos(0, 1, global: false);

        var pendientes = Channel.CreateUnbounded<Entrega>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false,
            AllowSynchronousContinuations = false
        });
        var consumidor = new EventingBasicConsumer(canal);
        // La memoria de Body pertenece al cliente y solo es válida durante el callback.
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
            logger.LogInformation("Consumidor de Ventas suscrito a {Cola} con confirmación manual y prefetch 1.", Cola);
            while (await pendientes.Reader.WaitToReadAsync(ct))
            {
                while (pendientes.Reader.TryRead(out var entrega))
                {
                    ct.ThrowIfCancellationRequested();
                    if (!canal.IsOpen) throw new IOException("El canal de Ventas se cerró antes de procesar la entrega.");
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
                try
                {
                    canal.BasicCancel(suscripcion);
                }
                catch (Exception ex)
                {
                    logger.LogWarning("No se pudo cancelar la suscripción de Ventas antes de liberar el canal ({TipoError}).", ex.GetType().Name);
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
            logger.LogWarning("Se rechazó una entrega de Ventas con routing key desconocido, JSON malformado o campos obligatorios inválidos.");
            ct.ThrowIfCancellationRequested();
            canal.BasicNack(entrega.Etiqueta, multiple: false, requeue: false);
            return;
        }

        for (var intento = 1; ; intento++)
        {
            ct.ThrowIfCancellationRequested();
            if (!canal.IsOpen) throw new IOException("El canal de Ventas se cerró durante el procesamiento.");
            try
            {
                await using var alcance = scopes.CreateAsyncScope();
                switch (evento)
                {
                    case StockDescontadoEvento descontado:
                        await alcance.ServiceProvider.GetRequiredService<IProcesarStockDescontado>().EjecutarAsync(descontado, ct);
                        break;
                    case StockFallidoEvento fallido:
                        await alcance.ServiceProvider.GetRequiredService<IProcesarStockFallido>().EjecutarAsync(fallido, ct);
                        break;
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                ct.ThrowIfCancellationRequested();
                if (intento < IntentosPorMensaje && EsTransitorio(ex))
                {
                    logger.LogWarning("Fallo transitorio al procesar una entrega de Ventas ({TipoError}). Intento {Intento}/{Maximo}; se reintentará sin reencolar.",
                        ex.GetType().Name, intento, IntentosPorMensaje);
                    await esperar(TimeSpan.FromSeconds(2), ct);
                    continue;
                }
                logger.LogError("Falló el procesamiento de una entrega de Ventas ({TipoError}) tras {Intentos} intento(s). Se rechazará sin reencolar.",
                    ex.GetType().Name, intento);
                canal.BasicNack(entrega.Etiqueta, multiple: false, requeue: false);
                return;
            }

            ct.ThrowIfCancellationRequested();
            // Un fallo de ACK debe recuperar el canal, nunca repetir aquí el caso de uso.
            canal.BasicAck(entrega.Etiqueta, multiple: false);
            return;
        }
    }

    private static object Deserializar(Entrega entrega)
    {
        switch (entrega.RoutingKey)
        {
            case "stock.descontado":
                var descontado = JsonSerializer.Deserialize<StockDescontadoEvento>(entrega.Cuerpo, OpcionesJson);
                if (descontado is null || !CamposValidos(descontado.MensajeId, descontado.VentaId, descontado.Usuario))
                    throw new JsonException("El evento de stock descontado es inválido.");
                return descontado;
            case "stock.fallido":
                var fallido = JsonSerializer.Deserialize<StockFallidoEvento>(entrega.Cuerpo, OpcionesJson);
                if (fallido is null || !CamposValidos(fallido.MensajeId, fallido.VentaId, fallido.Usuario) || string.IsNullOrWhiteSpace(fallido.Motivo))
                    throw new JsonException("El evento de stock fallido es inválido.");
                return fallido;
            default:
                throw new JsonException("El routing key no corresponde a los resultados de stock de Ventas.");
        }
    }

    private static bool CamposValidos(string? mensajeId, int ventaId, string? usuario) =>
        Guid.TryParse(mensajeId, out var id) && id != Guid.Empty && ventaId > 0 && !string.IsNullOrWhiteSpace(usuario);

    private static bool EsTransitorio(Exception error) => error is TimeoutException or IOException or SocketException ||
        error is MySqlException mysql && mysql.Number is 1040 or 1042 or 1203 or 1205 or 1213 or 2002 or 2003 or 2006 or 2013;

    private sealed record Entrega(ulong Etiqueta, string RoutingKey, byte[] Cuerpo);
}
