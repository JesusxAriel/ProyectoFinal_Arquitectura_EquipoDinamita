using System.Net;
using System.Text.Json;
using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Reportes;

public sealed class ReportesApiClient(HttpClient http) : IReportesApiClient
{
    public Task<ResultadoOperacion<ComprobanteGeneradoVm>> GenerarComprobanteAsync(int ventaId, CancellationToken ct) =>
        RespuestaGateway.Enviar<ComprobanteGeneradoVm>(http, HttpMethod.Post, $"api/reportes/comprobantes/{ventaId}", null, ct);

    public async Task<ResultadoOperacion<string>> ObtenerComprobanteHtmlAsync(int ventaId, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(RutaApiComprobante(ventaId), ct);
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
                return await CrearErrorComprobanteAsync(response, ct);

            var tipoContenido = response.Content.Headers.ContentType?.MediaType;
            if (!string.Equals(tipoContenido, "text/html", StringComparison.OrdinalIgnoreCase))
            {
                var mensaje = string.Equals(tipoContenido, "application/json", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(tipoContenido, "application/problem+json", StringComparison.OrdinalIgnoreCase)
                    ? "El servicio devolvió JSON cuando se esperaba el comprobante en HTML."
                    : "El servicio devolvió una respuesta que no es HTML.";
                return new(false, 502, null, mensaje);
            }

            var html = await response.Content.ReadAsStringAsync(ct);
            return string.IsNullOrWhiteSpace(html)
                ? new(false, 502, null, "El servicio devolvió un comprobante vacío.")
                : new(true, status, html, null);
        }
        catch (HttpRequestException)
        {
            return new(false, 503, null, "No se pudo conectar con el servicio de reportes.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, 504, null, "El servicio de reportes tardó demasiado en responder.");
        }
    }

    public Task<ResultadoOperacion<ListaVentasReporteVm>> ListarVentasAsync(
        FiltroListaVentas filtro, int pagina, int tamanoPagina, CancellationToken ct) =>
        RespuestaGateway.Enviar<ListaVentasReporteVm>(http, HttpMethod.Get,
            $"api/reportes/lista-ventas?pagina={pagina}&tamanoPagina={tamanoPagina}&{filtro.Consulta()}", null, ct);

    public Task<ResultadoOperacion<VentasPorCategoriaVm>> VentasPorCategoriaAsync(
        FiltroVentasPorCategoria filtro, CancellationToken ct) =>
        RespuestaGateway.Enviar<VentasPorCategoriaVm>(http, HttpMethod.Get,
            $"api/reportes/ventas-por-categoria?{filtro.Consulta()}", null, ct);

    public Task<ResultadoOperacion<PdfReporte>> PdfListaVentasAsync(FiltroListaVentas filtro, CancellationToken ct) =>
        DescargarPdfAsync($"api/reportes/lista-ventas/pdf?{filtro.Consulta()}", "lista-ventas.pdf", ct);

    public Task<ResultadoOperacion<PdfReporte>> PdfVentasPorCategoriaAsync(
        FiltroVentasPorCategoria filtro, CancellationToken ct) =>
        DescargarPdfAsync($"api/reportes/ventas-por-categoria/pdf?{filtro.Consulta()}", "ventas-por-categoria.pdf", ct);

    private async Task<ResultadoOperacion<PdfReporte>> DescargarPdfAsync(string ruta, string nombre, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(ruta, ct);
            var status = (int)response.StatusCode;
            if (!response.IsSuccessStatusCode)
                return new(false, status, null, await MensajeDePdfAsync(response, ct));
            if (response.Content.Headers.ContentType?.MediaType != "application/pdf")
                return new(false, 502, null, "El servicio devolvió una respuesta que no es un PDF.");

            var archivo = response.Content.Headers.ContentDisposition?.FileName?.Trim('"') ?? nombre;
            return new(true, status, new PdfReporte(await response.Content.ReadAsByteArrayAsync(ct), archivo), null);
        }
        catch (HttpRequestException)
        {
            return new(false, 503, null, "No se pudo conectar con el servicio de reportes.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new(false, 504, null, "El servicio de reportes tardó demasiado en responder.");
        }
    }

    private static async Task<string> MensajeDePdfAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var mensaje = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "La sesión no permite continuar. Vuelva a iniciar sesión.",
            HttpStatusCode.Forbidden => "No tiene permiso para generar este reporte.",
            _ => "No se pudo generar el reporte. Inténtelo de nuevo más tarde."
        };
        if (response.StatusCode != HttpStatusCode.BadRequest) return mensaje;

        try
        {
            using var documento = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            return documento.RootElement.TryGetProperty("detail", out var detalle) ? detalle.GetString() ?? mensaje : mensaje;
        }
        catch (JsonException)
        {
            return mensaje;
        }
    }

    public string UrlComprobante(int ventaId) => $"/Reportes/Comprobante?ventaId={ventaId}";

    private static string RutaApiComprobante(int ventaId) => $"api/reportes/comprobantes/{ventaId}";

    private static async Task<ResultadoOperacion<string>> CrearErrorComprobanteAsync(
        HttpResponseMessage response, CancellationToken ct)
    {
        var status = (int)response.StatusCode;
        var mensaje = response.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "La sesión no permite continuar. Vuelva a iniciar sesión.",
            HttpStatusCode.Forbidden => "No tiene permiso para ver este comprobante.",
            HttpStatusCode.NotFound => "El comprobante aún no está disponible.",
            >= HttpStatusCode.InternalServerError => "El servicio de reportes no está disponible en este momento.",
            _ => "No se pudo obtener el comprobante. Revise la solicitud."
        };
        string? codigo = null;
        IReadOnlyDictionary<string, string[]>? erroresCampos = null;

        try
        {
            using var documento = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            var error = documento.RootElement;
            if (error.ValueKind == JsonValueKind.Object)
            {
                if (error.TryGetProperty("code", out var code) && code.ValueKind == JsonValueKind.String)
                    codigo = code.GetString();

                if (status < 500 && status is not (401 or 403)
                    && error.TryGetProperty("detail", out var detail)
                    && detail.ValueKind == JsonValueKind.String)
                    mensaje = detail.GetString() ?? mensaje;

                if (status < 500 && error.TryGetProperty("errors", out var errors)
                    && errors.ValueKind == JsonValueKind.Object)
                    erroresCampos = errors.Deserialize<Dictionary<string, string[]>>();
            }
        }
        catch (JsonException)
        {
        }

        return new(false, status, null, mensaje, erroresCampos, codigo);
    }
}