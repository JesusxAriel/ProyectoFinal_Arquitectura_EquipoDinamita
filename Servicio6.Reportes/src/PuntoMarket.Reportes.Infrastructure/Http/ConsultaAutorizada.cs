using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using PuntoMarket.Reportes.Application.Ports;

namespace PuntoMarket.Reportes.Infrastructure.Http;

internal static class ConsultaAutorizada
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<T?> ObtenerAsync<T>(
        HttpClient http, string ruta, IAutorizacionActual autorizacion, ILogger logger, CancellationToken ct)
        where T : class
    {
        using var solicitud = new HttpRequestMessage(HttpMethod.Get, ruta);
        var encabezado = autorizacion.Encabezado;
        if (!string.IsNullOrWhiteSpace(encabezado))
            solicitud.Headers.TryAddWithoutValidation("Authorization", encabezado);

        try
        {
            using var respuesta = await http.SendAsync(solicitud, ct);
            if (respuesta.IsSuccessStatusCode)
                return await respuesta.Content.ReadFromJsonAsync<T>(Json, ct);

            logger.LogWarning("La consulta a {Ruta} respondió {Codigo}.", ruta, (int)respuesta.StatusCode);
            return null;
        }
        catch (Exception ex) when (!(ex is OperationCanceledException && ct.IsCancellationRequested))
        {
            logger.LogWarning(ex, "No se pudo consultar {Ruta} ({Tipo}).", ruta, ex.GetType().Name);
            return null;
        }
    }
}
