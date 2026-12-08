using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Proveedores.API.Http;
using Proveedores.API.Security;
using Proveedores.Application.Dtos;
using Proveedores.Application.UseCases;

namespace Proveedores.API.Controllers;

[ApiController]
[Route("api/proveedores")]
[Produces("application/json")]
public sealed class ProveedoresController : ControllerBase
{
    [HttpGet]
    [Authorize(Policy = Policies.Lectura)]
    [ProducesResponseType(typeof(PaginaResultado<ProveedorDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar(
        [FromQuery] ListarProveedoresQuery consulta,
        [FromServices] IListarProveedores caso,
        CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(consulta, ct);
        return r.IsSuccess ? Ok(r.Value) : this.ToProblem(r.Error);
    }

    [HttpGet("{id}")]
    [Authorize(Policy = Policies.Lectura)]
    [ProducesResponseType(typeof(ProveedorDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Obtener(string id, [FromServices] IObtenerProveedor caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(id, ct);
        return r.IsSuccess ? Ok(r.Value) : this.ToProblem(r.Error);
    }

    [HttpPost]
    [Authorize(Policy = Policies.Escritura)]
    [ProducesResponseType(typeof(ProveedorDto), StatusCodes.Status201Created)]
    public async Task<IActionResult> Crear(
        [FromBody] GuardarProveedorRequest request, [FromServices] ICrearProveedor caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(request, ct);
        return r.IsSuccess
            ? CreatedAtAction(nameof(Obtener), new { id = r.Value.Id }, r.Value)
            : this.ToProblem(r.Error);
    }

    [HttpPut("{id}")]
    [Authorize(Policy = Policies.Escritura)]
    [ProducesResponseType(typeof(ProveedorDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Actualizar(
        string id, [FromBody] GuardarProveedorRequest request, [FromServices] IActualizarProveedor caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(id, request, ct);
        return r.IsSuccess ? Ok(r.Value) : this.ToProblem(r.Error);
    }

    [HttpDelete("{id}")]
    [Authorize(Policy = Policies.Escritura)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> Desactivar(string id, [FromServices] IDesactivarProveedor caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(id, ct);
        return r.IsSuccess ? NoContent() : this.ToProblem(r.Error);
    }

    [HttpPatch("{id}/reactivar")]
    [Authorize(Policy = Policies.Escritura)]
    [ProducesResponseType(typeof(ProveedorDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Reactivar(string id, [FromServices] IReactivarProveedor caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(id, ct);
        return r.IsSuccess ? Ok(r.Value) : this.ToProblem(r.Error);
    }
}
