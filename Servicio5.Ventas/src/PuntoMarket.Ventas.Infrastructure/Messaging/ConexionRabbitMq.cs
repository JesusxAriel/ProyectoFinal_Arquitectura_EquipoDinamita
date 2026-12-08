using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace PuntoMarket.Ventas.Infrastructure.Messaging;

/// <summary>Comparte una conexión por instancia; cada llamador es dueño de su canal.</summary>
public sealed class ConexionRabbitMq : IDisposable
{
    private const int IntentosMaximos = 3;
    private const string ColaDeProductos = "productos.queue";
    private static readonly TimeSpan PausaEntreIntentos = TimeSpan.FromSeconds(2);
    private readonly object sincronizacion = new();
    private readonly RabbitMqOpciones opciones;
    private readonly Func<IConnection> crearConexion;
    private readonly Action<TimeSpan, CancellationToken> esperar;
    private readonly ILogger<ConexionRabbitMq> logger;
    private IConnection? conexion;
    private bool colaDeProductosDeclarada;
    private bool liberada;

    public ConexionRabbitMq(RabbitMqOpciones opciones, ILogger<ConexionRabbitMq> logger)
        : this(opciones, () => opciones.CrearFabrica().CreateConnection(), Esperar, logger)
    {
    }

    internal ConexionRabbitMq(RabbitMqOpciones opciones, Func<IConnection> crearConexion,
        Action<TimeSpan, CancellationToken> esperar, ILogger<ConexionRabbitMq> logger)
    {
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentNullException.ThrowIfNull(crearConexion);
        ArgumentNullException.ThrowIfNull(esperar);
        ArgumentNullException.ThrowIfNull(logger);
        this.opciones = opciones;
        this.crearConexion = crearConexion;
        this.esperar = esperar;
        this.logger = logger;
    }

    /// <summary>
    /// Entrega un canal nuevo con el exchange contractual declarado (y, en el primero de cada conexión,
    /// también la cola de Productos). Disponerlo con using y no compartirlo entre operaciones concurrentes.
    /// La API 6.6 abre la conexión de forma síncrona.
    /// </summary>
    public IModel CrearCanal(CancellationToken ct = default)
    {
        lock (sincronizacion)
        {
            ObjectDisposedException.ThrowIf(liberada, this);
            ct.ThrowIfCancellationRequested();
            if (conexion is { IsOpen: false })
            {
                conexion.Dispose();
                conexion = null;
                colaDeProductosDeclarada = false;
            }

            conexion ??= AbrirConReintentos(ct);
            ct.ThrowIfCancellationRequested();
            var canal = conexion.CreateModel();
            try
            {
                ct.ThrowIfCancellationRequested();
                canal.ExchangeDeclare(opciones.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, arguments: null);
                ct.ThrowIfCancellationRequested();
                if (!colaDeProductosDeclarada)
                {
                    DeclararColaDeProductos(canal);
                    colaDeProductosDeclarada = true;
                }
                return canal;
            }
            catch
            {
                canal.Dispose();
                throw;
            }
        }
    }

    public void Dispose()
    {
        lock (sincronizacion)
        {
            if (liberada) return;
            liberada = true;
            var anterior = conexion;
            conexion = null;
            try
            {
                anterior?.Abort(TimeSpan.FromSeconds(5));
            }
            finally
            {
                anterior?.Dispose();
            }
        }
    }

    /// <summary>
    /// Ventas publica con mandatory: true, así que la publicación falla si ninguna cola recibe el mensaje.
    /// Se declara aquí la cola de Productos para no depender de que Productos haya arrancado antes.
    /// La declaración es idempotente y debe tener los mismos argumentos que la del consumidor de Productos:
    /// si difieren, RabbitMQ rechaza la segunda declaración.
    /// </summary>
    private void DeclararColaDeProductos(IModel canal)
    {
        canal.QueueDeclare(ColaDeProductos, durable: true, exclusive: false, autoDelete: false, arguments: null);
        canal.QueueBind(ColaDeProductos, opciones.Exchange, "venta.creada", arguments: null);
        canal.QueueBind(ColaDeProductos, opciones.Exchange, "venta.anulada", arguments: null);
    }

    private IConnection AbrirConReintentos(CancellationToken ct)
    {
        for (var intento = 1; ; intento++)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                return crearConexion();
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && intento < IntentosMaximos &&
                ex is BrokerUnreachableException or SocketException or IOException or TimeoutException)
            {
                logger.LogWarning(
                    "No se pudo conectar a RabbitMQ (intento {Intento}/{Maximo}). Se reintentará en {Segundos} segundos.",
                    intento, IntentosMaximos, PausaEntreIntentos.TotalSeconds);
                esperar(PausaEntreIntentos, ct);
            }
        }
    }

    private static void Esperar(TimeSpan duracion, CancellationToken ct)
    {
        if (ct.WaitHandle.WaitOne(duracion))
            ct.ThrowIfCancellationRequested();
    }
}
