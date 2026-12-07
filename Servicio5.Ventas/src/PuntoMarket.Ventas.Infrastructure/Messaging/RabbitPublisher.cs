using System.Text.Json;
using PuntoMarket.Ventas.Application.Ports;
using RabbitMQ.Client;
using RabbitMQ.Client.Events;
using RabbitMQ.Client.Exceptions;

namespace PuntoMarket.Ventas.Infrastructure.Messaging;

public sealed class RabbitPublisher : IEventPublisher
{
    private static readonly JsonSerializerOptions OpcionesJson = new(JsonSerializerDefaults.Web);
    private readonly Func<CancellationToken, IModel> crearCanal;
    private readonly RabbitMqOpciones opciones;
    private readonly TimeSpan esperaConfirmacion;

    public RabbitPublisher(ConexionRabbitMq conexion, RabbitMqOpciones opciones)
        : this(conexion is null ? throw new ArgumentNullException(nameof(conexion)) : conexion.CrearCanal,
            opciones, TimeSpan.FromSeconds(5))
    {
    }

    internal RabbitPublisher(Func<CancellationToken, IModel> crearCanal, RabbitMqOpciones opciones,
        TimeSpan esperaConfirmacion)
    {
        ArgumentNullException.ThrowIfNull(crearCanal);
        ArgumentNullException.ThrowIfNull(opciones);
        ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(esperaConfirmacion, TimeSpan.Zero);
        this.crearCanal = crearCanal;
        this.opciones = opciones;
        this.esperaConfirmacion = esperaConfirmacion;
    }

    public async Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(evento);
        if (routingKey is not ("venta.creada" or "venta.confirmada" or "venta.anulada"))
            throw new ArgumentException("El routing key debe corresponder a un evento contractual publicado por Ventas.", nameof(routingKey));

        var cuerpo = JsonSerializer.SerializeToUtf8Bytes(evento, evento.GetType(), OpcionesJson);
        using var documento = JsonDocument.Parse(cuerpo);
        if (documento.RootElement.ValueKind != JsonValueKind.Object ||
            !documento.RootElement.TryGetProperty("mensajeId", out var identificador) ||
            identificador.ValueKind != JsonValueKind.String ||
            !Guid.TryParse(identificador.GetString(), out var mensajeId) || mensajeId == Guid.Empty)
            throw new ArgumentException("El evento debe contener su mensajeId original como un GUID válido y distinto de Guid.Empty.", nameof(evento));

        ct.ThrowIfCancellationRequested();
        using var canal = crearCanal(ct);
        canal.ConfirmSelect();
        var secuencia = canal.NextPublishSeqNo;
        var confirmacion = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        void Confirmar(object? sender, BasicAckEventArgs args)
        {
            if (args.DeliveryTag == secuencia || args.Multiple && args.DeliveryTag >= secuencia)
                confirmacion.TrySetResult(true);
        }

        void Rechazar(object? sender, BasicNackEventArgs args)
        {
            if (args.DeliveryTag == secuencia || args.Multiple && args.DeliveryTag >= secuencia)
                confirmacion.TrySetException(new IOException("RabbitMQ rechazó la publicación mediante un NACK."));
        }

        void Devolver(object? sender, BasicReturnEventArgs args) =>
            confirmacion.TrySetException(new IOException($"RabbitMQ devolvió el mensaje sin enrutar (código {args.ReplyCode})."));

        void Cerrar(object? sender, ShutdownEventArgs args) =>
            confirmacion.TrySetException(new OperationInterruptedException(args));

        canal.BasicAcks += Confirmar;
        canal.BasicNacks += Rechazar;
        canal.BasicReturn += Devolver;
        canal.ModelShutdown += Cerrar;
        try
        {
            var propiedades = canal.CreateBasicProperties();
            propiedades.ContentType = "application/json";
            propiedades.ContentEncoding = "utf-8";
            propiedades.DeliveryMode = 2;
            propiedades.MessageId = identificador.GetString();

            ct.ThrowIfCancellationRequested();
            canal.BasicPublish(opciones.Exchange, routingKey, mandatory: true, propiedades, cuerpo);
            ct.ThrowIfCancellationRequested();
            try
            {
                await confirmacion.Task.WaitAsync(esperaConfirmacion, ct).ConfigureAwait(false);
            }
            catch (TimeoutException ex)
            {
                throw new TimeoutException("RabbitMQ no confirmó la publicación dentro del tiempo permitido.", ex);
            }
            ct.ThrowIfCancellationRequested();
        }
        finally
        {
            canal.BasicAcks -= Confirmar;
            canal.BasicNacks -= Rechazar;
            canal.BasicReturn -= Devolver;
            canal.ModelShutdown -= Cerrar;
        }
    }
}
