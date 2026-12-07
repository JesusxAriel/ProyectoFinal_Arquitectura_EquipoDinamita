using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Application.UseCases;

internal static class ValidacionEventosVenta
{
    public static Result Validar(VentaCreadaEvento? evento) => evento is not null &&
        CamposValidos(evento.MensajeId, evento.VentaId, evento.Usuario, evento.Lineas)
            ? Result.Success() : Invalido("VentaCreada");

    public static Result Validar(VentaAnuladaEvento? evento) => evento is not null &&
        CamposValidos(evento.MensajeId, evento.VentaId, evento.Usuario, evento.Lineas) &&
        !string.IsNullOrWhiteSpace(evento.Motivo)
            ? Result.Success() : Invalido("VentaAnulada");

    private static bool CamposValidos(string? mensajeId, int ventaId, string? usuario, IReadOnlyList<LineaEvento>? lineas) =>
        Guid.TryParse(mensajeId, out var id) && id != Guid.Empty && ventaId > 0 &&
        !string.IsNullOrWhiteSpace(usuario) && lineas is { Count: > 0 } &&
        lineas.All(linea => linea is not null && linea.ProductoId > 0 && linea.Cantidad > 0);

    private static Result Invalido(string evento) => Result.Failure(Error.Validation(
        $"Evento.{evento}Invalida", "El evento debe incluir un identificador GUID no vacío, una venta positiva, un usuario y líneas válidas; la anulación requiere motivo."));
}
