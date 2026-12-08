using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Reportes.Api.Security;
using PuntoMarket.Reportes.Application.Resumen;

namespace PuntoMarket.Reportes.Api.Controllers;

[ApiController, Route("api/reportes/resumen")]
[Authorize(Policy = PoliticasDeAutorizacion.ConsultarReportes)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class ResumenController(IResumenService servicio) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(ResumenDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Obtener(CancellationToken ct) => Ok(await servicio.ObtenerAsync(ct));
}
