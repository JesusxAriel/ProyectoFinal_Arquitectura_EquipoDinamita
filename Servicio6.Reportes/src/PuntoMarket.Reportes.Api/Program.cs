using PuntoMarket.Reportes.Api.Http;
using PuntoMarket.Reportes.Api.Security;
using PuntoMarket.Reportes.Application.DependencyInjection;
using PuntoMarket.Reportes.Infrastructure.DependencyInjection;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AgregarAutenticacionKeycloak(builder.Configuration);
builder.Services.AgregarAutorizacionReportes();
builder.Services.AddReportesApplication();
builder.Services.AddReportesInfrastructure(builder.Configuration);
builder.Services.AddReportesClienteVentas(builder.Configuration);
builder.Services.AddReportesMensajeria(builder.Configuration);
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<GlobalExceptionHandler>();

var app = builder.Build();

app.UseExceptionHandler();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/api/reportes/salud", () => Results.Ok(new { estado = "activo" })).AllowAnonymous();

app.Run();

// Permite a las pruebas de integración crear la aplicación con WebApplicationFactory.
public partial class Program;
