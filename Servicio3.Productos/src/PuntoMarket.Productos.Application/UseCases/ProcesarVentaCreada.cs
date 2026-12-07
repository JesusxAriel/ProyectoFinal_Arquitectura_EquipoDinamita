using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.UseCases;

/// <summary>Procesa una venta usando operaciones independientes; los reintentos pueden repetir el descuento.</summary>
public sealed class ProcesarVentaCreada : IProcesarVentaCreada
{
    private readonly IStockRepository stock;
    private readonly IEventPublisher publicador;
    private readonly IMensajesProcesadosRepository mensajes;

    public ProcesarVentaCreada(IStockRepository stock, IEventPublisher publicador, IMensajesProcesadosRepository mensajes)
    {
        ArgumentNullException.ThrowIfNull(stock);
        ArgumentNullException.ThrowIfNull(publicador);
        ArgumentNullException.ThrowIfNull(mensajes);
        this.stock = stock;
        this.publicador = publicador;
        this.mensajes = mensajes;
    }

    public async Task<Result> EjecutarAsync(VentaCreadaEvento evento, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var validacion = ValidacionEventosVenta.Validar(evento);
        if (validacion.IsFailure) return validacion;
        var procesado = await mensajes.YaProcesadoAsync(evento.MensajeId, ct);
        ct.ThrowIfCancellationRequested();
        if (procesado) return Result.Success();

        // No se eliminan, suman ni reordenan líneas: el puerto exige todo o nada para todas ellas.
        var lineas = evento.Lineas.Select(linea => new LineaStock(linea.ProductoId, linea.Cantidad)).ToArray();
        var descuento = await stock.DescontarAsync(lineas, ct);
        ct.ThrowIfCancellationRequested();
        if (descuento.IsFailure && descuento.Error.Type is not (ErrorType.Validation or ErrorType.NotFound or ErrorType.Conflict))
            return descuento;

        var routingKey = descuento.IsSuccess ? "stock.descontado" : "stock.fallido";
        if (descuento.IsFailure && string.IsNullOrWhiteSpace(descuento.Error.Message))
            throw new InvalidOperationException("El repositorio de stock debe proporcionar un motivo para el rechazo de negocio.");
        var mensajeId = IdentidadRespuestaStock.Crear(evento.MensajeId, routingKey);
        object respuesta = descuento.IsSuccess
            ? new StockDescontadoEvento(mensajeId, evento.VentaId, evento.Usuario)
            : new StockFallidoEvento(mensajeId, evento.VentaId, evento.Usuario, descuento.Error.Message);
        await publicador.PublicarAsync(routingKey, respuesta, ct);
        ct.ThrowIfCancellationRequested();
        await mensajes.MarcarAsync(evento.MensajeId, ct);
        ct.ThrowIfCancellationRequested();
        return Result.Success();
    }
}
