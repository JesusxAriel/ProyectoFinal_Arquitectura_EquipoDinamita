using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Reportes.Api.Security;
using PuntoMarket.Reportes.Application.ListaVentas;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Api.Controllers;

[ApiController, Route("api/reportes/lista-ventas")]
[Authorize(Policy = PoliticasDeAutorizacion.ConsultarReportes)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ListaVentasController(IListaVentasService servicio) : ControllerBase
{
    private const int SegundosParaReintentar = 5;

    [HttpGet]
    [ProducesResponseType(typeof(PaginaResultado<VentaListadoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status503ServiceUnavailable)]
    public async Task<IActionResult> Listar([FromQuery] int pagina = 1, [FromQuery] int tamanoPagina = 10,
        [FromQuery] string ordenarPor = "fecha", [FromQuery] bool descendente = true, CancellationToken ct = default)
    {
        var resultado = await servicio.ListarAsync(new ConsultaListaVentas(pagina, tamanoPagina, ordenarPor, descendente), ct);
        if (resultado.IsOk) return Ok(resultado.Value);

        if (resultado.Tipo == TipoError.NoDisponible)
        {
            Response.Headers.RetryAfter = SegundosParaReintentar.ToString();
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Servicio de ventas no disponible.", detail: resultado.Error);
        }

        return Problem(statusCode: StatusCodes.Status400BadRequest, title: "Solicitud no válida.", detail: resultado.Error);
    }
}
