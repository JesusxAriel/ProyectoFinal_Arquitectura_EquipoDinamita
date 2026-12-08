using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Reportes.Application.Pdf;
using PuntoMarket.Reportes.Application.Ports.Comunes;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Api.Http;

public static class RespuestasDeReporte
{
    private const int SegundosParaReintentar = 5;

    public static IActionResult Fallo(this ControllerBase controlador, TipoError tipo, string detalle, string tituloNoDisponible)
    {
        if (tipo != TipoError.NoDisponible)
            return controlador.Problem(statusCode: StatusCodes.Status400BadRequest, title: "Solicitud no válida.", detail: detalle);

        controlador.Response.Headers.RetryAfter = SegundosParaReintentar.ToString();
        return controlador.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: tituloNoDisponible, detail: detalle);
    }

    public static FirmaDeReporte Firma(this ControllerBase _, IUsuarioActual usuario, TimeProvider reloj) =>
        new(usuario.Username, HoraBolivia.DesdeUtc(reloj.GetUtcNow().UtcDateTime));

    public static IActionResult DocumentoPdf(this ControllerBase controlador, byte[] contenido, string nombre, FirmaDeReporte firma)
    {
        controlador.Response.Headers.ContentDisposition = $"inline; filename=\"{nombre}_{firma.GeneradoEn:yyyy-MM-dd}.pdf\"";
        return controlador.File(contenido, "application/pdf");
    }
}
