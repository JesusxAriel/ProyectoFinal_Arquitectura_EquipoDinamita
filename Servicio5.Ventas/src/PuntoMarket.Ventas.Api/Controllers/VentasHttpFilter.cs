using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace PuntoMarket.Ventas.Api.Controllers;

public sealed class VentasHttpFilter(ILogger<VentasHttpFilter> logger) : IAsyncActionFilter, IExceptionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (!context.ModelState.IsValid)
        {
            context.Result = CrearProblema(context.HttpContext, StatusCodes.Status400BadRequest,
                "Solicitud no válida.", "Revise el cuerpo y los parámetros de la solicitud.");
            return;
        }
        await next();
    }

    public void OnException(ExceptionContext context)
    {
        if (context.Exception is OperationCanceledException && context.HttpContext.RequestAborted.IsCancellationRequested)
            return;

        logger.LogError("Falló una operación HTTP de Ventas ({TipoError}).", context.Exception.GetType().Name);
        context.Result = CrearProblema(context.HttpContext, StatusCodes.Status500InternalServerError,
            "No se pudo completar la operación.", "Ocurrió un error al atender la solicitud de Ventas.");
        context.ExceptionHandled = true;
    }

    private static ObjectResult CrearProblema(HttpContext context, int estado, string titulo, string detalle) =>
        new(new ProblemDetails { Status = estado, Title = titulo, Detail = detalle, Instance = context.Request.Path })
        {
            StatusCode = estado,
            ContentTypes = { "application/problem+json" }
        };
}
