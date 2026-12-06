using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.Mensajeria;

public enum ResultadoMensaje
{
    /// <summary>Se aplicó el evento y se marcó el mensajeId.</summary>
    Procesado,

    /// <summary>El mensajeId ya estaba procesado: no se hizo nada.</summary>
    Duplicado,

    /// <summary>Los datos del evento no son válidos: reintentar no lo arregla.</summary>
    Invalido,

    /// <summary>Todavía no se puede aplicar (por ejemplo, la anulación llegó antes que el comprobante): reintentar luego.</summary>
    Pendiente
}

public interface IManejadorEventosVenta
{
    Task<ResultadoMensaje> ManejarAsync(VentaConfirmadaEvento evento, CancellationToken ct);
    Task<ResultadoMensaje> ManejarAsync(VentaAnuladaEvento evento, CancellationToken ct);
}

/// <summary>
/// Aplica los eventos de Ventas a la copia local de Reportes. Es idempotente: el mensajeId se revisa
/// antes y se marca después de aplicar el cambio. Los errores de infraestructura (MySQL caído, etc.)
/// se propagan como excepción para que el consumidor reintente sin descartar el mensaje.
/// </summary>
public sealed class ManejadorEventosVenta(IComprobanteRepository comprobantes, IMensajesProcesadosRepository procesados)
    : IManejadorEventosVenta
{
    public async Task<ResultadoMensaje> ManejarAsync(VentaConfirmadaEvento evento, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(evento.MensajeId)) return ResultadoMensaje.Invalido;
        if (await procesados.YaProcesadoAsync(evento.MensajeId, ct)) return ResultadoMensaje.Duplicado;

        var lineas = evento.Lineas?.Select(l => new LineaComprobante(l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Subtotal)).ToList();
        var cliente = evento.Cliente is null ? null : new ClienteComprobante(evento.Cliente.Id, evento.Cliente.NitCi, evento.Cliente.RazonSocial);
        var creado = Comprobante.Crear(evento.VentaId, evento.NroComprobante, evento.Fecha, evento.Usuario, cliente,
            lineas, evento.Subtotal, evento.Descuento, evento.Total);
        if (creado.IsFail) return ResultadoMensaje.Invalido;

        await comprobantes.GuardarAsync(creado.Value, ct);
        await procesados.MarcarAsync(evento.MensajeId, ct);
        return ResultadoMensaje.Procesado;
    }

    public async Task<ResultadoMensaje> ManejarAsync(VentaAnuladaEvento evento, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(evento.MensajeId) || string.IsNullOrWhiteSpace(evento.Motivo)) return ResultadoMensaje.Invalido;
        if (await procesados.YaProcesadoAsync(evento.MensajeId, ct)) return ResultadoMensaje.Duplicado;

        if (!await comprobantes.MarcarAnuladoAsync(evento.VentaId, evento.Motivo.Trim(), ct))
            return ResultadoMensaje.Pendiente;

        await procesados.MarcarAsync(evento.MensajeId, ct);
        return ResultadoMensaje.Procesado;
    }
}
