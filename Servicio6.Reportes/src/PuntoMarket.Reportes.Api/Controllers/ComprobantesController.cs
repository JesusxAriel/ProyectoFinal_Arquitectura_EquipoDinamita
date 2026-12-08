using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Reportes.Api.Security;
using PuntoMarket.Reportes.Application.Comprobantes;
using PuntoMarket.Reportes.Application.Ports.Comunes;

namespace PuntoMarket.Reportes.Api.Controllers;

[ApiController, Route("api/reportes/comprobantes/{ventaId:int}")]
[Authorize(Policy = PoliticasDeAutorizacion.ConsultarReportes)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ComprobantesController(IComprobanteService comprobantes, IGeneradorComprobante generador) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ComprobanteGeneradoDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Generar(int ventaId, [FromServices] IUsuarioActual usuario, CancellationToken ct) =>
        await comprobantes.GenerarAsync(ventaId, usuario.Username, ct) is { } generado ? Ok(generado) : NoEncontrado(ventaId);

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
