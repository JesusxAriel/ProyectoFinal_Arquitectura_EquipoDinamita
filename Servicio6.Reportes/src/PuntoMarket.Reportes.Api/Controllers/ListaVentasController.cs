using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Reportes.Api.Http;
using PuntoMarket.Reportes.Api.Security;
using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Application.Pdf;
using PuntoMarket.Reportes.Application.Ports.Comunes;

namespace PuntoMarket.Reportes.Api.Controllers;

[ApiController, Route("api/reportes/lista-ventas")]
[Authorize(Policy = PoliticasDeAutorizacion.ConsultarReportes)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ListaVentasController(IListaVentasService servicio) : ControllerBase
{
    private const string TituloNoDisponible = "Servicio de ventas no disponible.";

    [HttpGet]
    [ProducesResponseType(typeof(PaginaResultado<VentaListadoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Listar([FromQuery] int pagina = 1, [FromQuery] int tamanoPagina = 10,
        [FromQuery] string ordenarPor = "fecha", [FromQuery] bool descendente = true,
        [FromQuery] string? desde = null, [FromQuery] string? hasta = null, [FromQuery] string? estado = null,
        [FromQuery] int? clienteId = null, CancellationToken ct = default)
    {
        var resultado = await servicio.ListarAsync(
            new ConsultaListaVentas(pagina, tamanoPagina, ordenarPor, descendente, desde, hasta, estado, clienteId), ct);
        return resultado.IsOk ? Ok(resultado.Value) : this.Fallo(resultado.Tipo, resultado.Error, TituloNoDisponible);
    }

    [HttpGet("pdf")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Pdf([FromServices] IGeneradorReportePdf generador,
        [FromServices] IUsuarioActual usuario, [FromServices] TimeProvider reloj,
        [FromQuery] string ordenarPor = "fecha", [FromQuery] bool descendente = true,
        [FromQuery] string? desde = null, [FromQuery] string? hasta = null, [FromQuery] string? estado = null,
        [FromQuery] int? clienteId = null, CancellationToken ct = default)
    {
        var resultado = await servicio.ReporteAsync(
            new ConsultaListaVentas(1, 1, ordenarPor, descendente, desde, hasta, estado, clienteId), ct);
        if (resultado.IsFail) return this.Fallo(resultado.Tipo, resultado.Error, TituloNoDisponible);

        var firma = this.Firma(usuario, reloj);
        return this.DocumentoPdf(generador.ListaVentas(resultado.Value, firma), "lista-ventas", firma);
    }
}
