using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Ventas.Api.Contracts;
using PuntoMarket.Ventas.Api.Security;
using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Application.UseCases;

namespace PuntoMarket.Ventas.Api.Controllers;

[ApiController]
[Route("api/ventas")]
[TypeFilter(typeof(VentasHttpFilter), Order = -3000)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
[ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status500InternalServerError)]
public sealed class VentasController : ControllerBase
{
    private readonly ICrearVenta crearVenta;
    private readonly IConsultarVentas consultarVentas;
    private readonly IAnularVenta anularVenta;
    private readonly IUsuarioActual usuarioActual;

    public VentasController(ICrearVenta crearVenta, IConsultarVentas consultarVentas,
        IAnularVenta anularVenta, IUsuarioActual usuarioActual)
    {
        ArgumentNullException.ThrowIfNull(crearVenta);
        ArgumentNullException.ThrowIfNull(consultarVentas);
        ArgumentNullException.ThrowIfNull(anularVenta);
        ArgumentNullException.ThrowIfNull(usuarioActual);
        this.crearVenta = crearVenta;
        this.consultarVentas = consultarVentas;
        this.anularVenta = anularVenta;
        this.usuarioActual = usuarioActual;
    }

    [HttpPost]
    [Authorize(Policy = Policies.RegistrarYConsultar)]
    [ProducesResponseType(typeof(VentaCreadaDto), StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Crear([FromBody] CrearVentaCommand comando, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (comando is null || comando.IdCliente <= 0 || comando.Lineas is not { Count: > 0 } ||
            comando.Lineas.Any(linea => linea is null || linea.ProductoId <= 0 ||
                string.IsNullOrWhiteSpace(linea.Descripcion) || linea.Cantidad <= 0 || linea.PrecioUnitario < 0))
            return SolicitudInvalida("Indique un cliente y al menos una línea con producto, descripción, cantidad positiva y precio no negativo.");

        var resultado = await crearVenta.EjecutarAsync(comando, usuarioActual.Username, ct);
        return resultado.IsOk && resultado.Value is not null ? Accepted(resultado.Value) : FalloSinClasificar();
    }

    [HttpGet]
    [Authorize(Policy = Policies.RegistrarYConsultar)]
    [ProducesResponseType(typeof(PaginaResultado<VentaResumenDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> Listar([FromQuery] ListarVentasQuery consulta, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var estado = string.IsNullOrEmpty(consulta.Estado) ? null : consulta.Estado;
        if (consulta.Pagina <= 0 || consulta.TamanoPagina <= 0 ||
            estado is not (null or "Pendiente" or "Confirmada" or "Anulada" or "Cancelada"))
            return SolicitudInvalida("La página y el tamaño de página deben ser positivos y el estado debe ser uno de los estados contractuales.");

        var resultado = await consultarVentas.ListarAsync(consulta with { Estado = estado }, ct);
        // El caso de uso y el repositorio deben ordenar globalmente por fecha descendente antes de paginar.
        return resultado.IsOk && resultado.Value is not null ? Ok(resultado.Value) : FalloSinClasificar();
    }

    [HttpGet("{id:int}")]
    [Authorize(Policy = Policies.RegistrarYConsultar)]
    [ProducesResponseType(typeof(VentaDetalleDto), StatusCodes.Status200OK)]
    public async Task<IActionResult> Obtener(int id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (id <= 0) return SolicitudInvalida("El identificador de la venta debe ser positivo.");

        var resultado = await consultarVentas.ObtenerAsync(id, ct);
        return resultado.IsOk && resultado.Value is not null ? Ok(resultado.Value) : FalloSinClasificar();
    }

    [HttpPost("{id:int}/anular")]
    [Authorize(Policy = Policies.Anular)]
    [ProducesResponseType(StatusCodes.Status202Accepted)]
    public async Task<IActionResult> Anular(int id, [FromBody] AnularVentaRequest solicitud, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        if (id <= 0 || solicitud is null || string.IsNullOrWhiteSpace(solicitud.Motivo))
            return SolicitudInvalida("Indique un identificador de venta positivo y el motivo de anulación.");

        var resultado = await anularVenta.EjecutarAsync(id, solicitud.Motivo, usuarioActual.Username, ct);
        return resultado.IsOk ? Accepted(new { ventaId = id, estado = "Anulada" }) : FalloSinClasificar();
    }

    private ObjectResult SolicitudInvalida(string detalle) =>
        Problem(statusCode: StatusCodes.Status400BadRequest, title: "Solicitud no válida.", detail: detalle);

    private ObjectResult FalloSinClasificar() =>
        // Result solo ofrece Error como texto: no permite distinguir 404, 409, 422 o 503 de forma fiable.
        Problem(statusCode: StatusCodes.Status500InternalServerError, title: "No se pudo completar la operación.",
            detail: "El caso de uso no pudo completar la solicitud de Ventas.");
}
