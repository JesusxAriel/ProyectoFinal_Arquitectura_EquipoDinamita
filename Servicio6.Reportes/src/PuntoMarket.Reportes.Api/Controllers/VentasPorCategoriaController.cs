using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Reportes.Api.Http;
using PuntoMarket.Reportes.Api.Security;
using PuntoMarket.Reportes.Application.Pdf;
using PuntoMarket.Reportes.Application.Ports.Comunes;
using PuntoMarket.Reportes.Application.VentasPorCategoria;

namespace PuntoMarket.Reportes.Api.Controllers;

[ApiController, Route("api/reportes/ventas-por-categoria")]
[Authorize(Policy = PoliticasDeAutorizacion.ConsultarReportes)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class VentasPorCategoriaController(IVentasPorCategoriaService servicio) : ControllerBase
{
    private const string TituloNoDisponible = "Servicio de productos no disponible.";

    [HttpGet]
    [ProducesResponseType(typeof(VentasPorCategoriaDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Obtener([FromQuery] string? desde = null, [FromQuery] string? hasta = null,
        [FromQuery] string? categoria = null, [FromQuery] string? primeras = null, CancellationToken ct = default)
    {
        var resultado = await servicio.ObtenerAsync(new ConsultaVentasPorCategoria(desde, hasta, categoria, primeras), ct);
        return resultado.IsOk ? Ok(resultado.Value) : this.Fallo(resultado.Tipo, resultado.Error, TituloNoDisponible);
    }

    [HttpGet("pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Pdf([FromServices] IGeneradorReportePdf generador,
        [FromServices] IUsuarioActual usuario, [FromServices] TimeProvider reloj,
        [FromQuery] string? desde = null, [FromQuery] string? hasta = null,
        [FromQuery] string? categoria = null, [FromQuery] string? primeras = null, CancellationToken ct = default)
    {
        var resultado = await servicio.ObtenerAsync(new ConsultaVentasPorCategoria(desde, hasta, categoria, primeras), ct);
        if (resultado.IsFail) return this.Fallo(resultado.Tipo, resultado.Error, TituloNoDisponible);

        var firma = this.Firma(usuario, reloj);
        return this.DocumentoPdf(generador.VentasPorCategoria(resultado.Value, firma), "ventas-por-categoria", firma);
    }
}
