using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Reportes.Api.Security;
using PuntoMarket.Reportes.Application.Comprobantes;

namespace PuntoMarket.Reportes.Api.Controllers;

/// <summary>Reporte 1: comprobante de venta, armado con la copia local de Reportes.</summary>
[ApiController, Route("api/reportes/comprobantes/{ventaId:int}")]
[Authorize(Policy = PoliticasDeAutorizacion.ConsultarReportes)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ComprobantesController(IComprobanteService comprobantes, IGeneradorComprobante generador) : ControllerBase
{
    /// <summary>Genera (o regenera) el comprobante de la venta.</summary>
    [HttpPost]
    [ProducesResponseType(typeof(ComprobanteGeneradoDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Generar(int ventaId, CancellationToken ct) =>
        await comprobantes.GenerarAsync(ventaId, ct) is { } generado ? Ok(generado) : NoEncontrado(ventaId);

    /// <summary>Devuelve el comprobante en HTML, listo para imprimir a PDF desde el navegador.</summary>
    [HttpGet]
    [Produces("text/html")]
    public async Task<IActionResult> Html(int ventaId, CancellationToken ct)
    {
        var comprobante = await comprobantes.ObtenerAsync(ventaId, ct);
        return comprobante is null
            ? NoEncontrado(ventaId)
            : Content(generador.GenerarHtml(comprobante), "text/html; charset=utf-8");
    }

    private ObjectResult NoEncontrado(int ventaId) => Problem(
        statusCode: StatusCodes.Status404NotFound,
        title: "Comprobante no encontrado.",
        detail: $"No existe un comprobante para la venta {ventaId}. Verifique que la venta esté confirmada.");
}
