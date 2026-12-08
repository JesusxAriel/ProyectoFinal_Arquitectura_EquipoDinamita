using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Api.Http;

public static class ResultHttpMapper
{
    public static IActionResult ToProblem(this ControllerBase controlador, Result resultado)
    {
        var (estado, titulo) = (resultado.IsFail ? resultado.ErrorType : ErrorType.Ninguno) switch
        {
            ErrorType.NoEncontrado => (StatusCodes.Status404NotFound, "Recurso no encontrado."),
            ErrorType.Conflicto => (StatusCodes.Status409Conflict, "Conflicto de negocio."),
            ErrorType.Validacion => (StatusCodes.Status400BadRequest, "Datos inválidos."),
            ErrorType.NoDisponible => (StatusCodes.Status503ServiceUnavailable, "Servicio no disponible."),
            _ => (StatusCodes.Status500InternalServerError, "Error interno.")
        };

        var problema = new ProblemDetails
        {
            Status = estado,
            Title = titulo,
            Detail = estado == StatusCodes.Status500InternalServerError
                ? "No se pudo completar la solicitud de Ventas."
                : resultado.Error
        };
        return new ObjectResult(problema) { StatusCode = estado };
    }
}
