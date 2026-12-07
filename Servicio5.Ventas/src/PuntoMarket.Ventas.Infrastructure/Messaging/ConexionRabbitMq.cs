using System.Net.Sockets;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;
using RabbitMQ.Client.Exceptions;

namespace PuntoMarket.Ventas.Infrastructure.Messaging;

/// <summary>Comparte una conexión por instancia; cada llamador es dueño de su canal.</summary>
public sealed class ConexionRabbitMq : IDisposable
{
    private const int IntentosMaximos = 3;
    private static readonly TimeSpan PausaEntreIntentos = TimeSpan.FromSeconds(2);
    private readonly object sincronizacion = new();
    private readonly RabbitMqOpciones opciones;
    private readonly Func<IConnection> crearConexion;
    private readonly Action<TimeSpan, CancellationToken> esperar;
    private readonly ILogger<ConexionRabbitMq> logger;
    private IConnection? conexion;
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
    /// Entrega un canal nuevo con el exchange contractual declarado. Disponerlo con using y no
    /// compartirlo entre operaciones concurrentes. La API 6.6 abre la conexión de forma síncrona.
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
            }

            conexion ??= AbrirConReintentos(ct);
            ct.ThrowIfCancellationRequested();
            var canal = conexion.CreateModel();
            try
            {
                ct.ThrowIfCancellationRequested();
                canal.ExchangeDeclare(opciones.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, arguments: null);
                ct.ThrowIfCancellationRequested();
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
