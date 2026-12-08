using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Infrastructure.Ventas;

public sealed class VentasHttpClient(HttpClient http, IAutorizacionActual autorizacion, ILogger<VentasHttpClient> logger) : IVentasClient
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(int pagina, int tamanoPagina, CancellationToken ct)
    {
        using var solicitud = Solicitud($"api/ventas?pagina={pagina}&tamanoPagina={tamanoPagina}");

        try
        {
            using var respuesta = await http.SendAsync(solicitud, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogWarning("Ventas respondió {Codigo} al listar ventas.", (int)respuesta.StatusCode);
                return NoDisponible();
            }

            var contenido = await respuesta.Content.ReadFromJsonAsync<PaginaResultado<VentaListadoDto>>(Json, ct);
            return contenido is null ? NoDisponible() : Result<PaginaResultado<VentaListadoDto>>.Ok(contenido);
        }
        catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "No se pudo consultar a Ventas ({Tipo}).", ex.GetType().Name);
            return NoDisponible();
        }
    }

    public async Task<string?> EtiquetaDeDescuentoAsync(int ventaId, CancellationToken ct)
    {
        using var solicitud = Solicitud($"api/ventas/{ventaId}");
        try
        {
            using var respuesta = await http.SendAsync(solicitud, ct);
            if (!respuesta.IsSuccessStatusCode)
            {
                logger.LogWarning("Ventas respondió {Codigo} al consultar el descuento.", (int)respuesta.StatusCode);
                return null;
            }

            return (await respuesta.Content.ReadFromJsonAsync<VentaConDescuento>(Json, ct))?.EtiquetaDescuento;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "No se pudo consultar a Ventas ({Tipo}).", ex.GetType().Name);
            return null;
        }
    }

    private HttpRequestMessage Solicitud(string ruta)
    {
        var solicitud = new HttpRequestMessage(HttpMethod.Get, ruta);
        var encabezado = autorizacion.Encabezado;
        if (!string.IsNullOrWhiteSpace(encabezado))
            solicitud.Headers.TryAddWithoutValidation("Authorization", encabezado);
        return solicitud;
    }

    private sealed record VentaConDescuento(string? EtiquetaDescuento);

    private static Result<PaginaResultado<VentaListadoDto>> NoDisponible() =>
        Result<PaginaResultado<VentaListadoDto>>.Fail(ListaVentasService.MensajeVentasNoDisponible, TipoError.NoDisponible);
}
