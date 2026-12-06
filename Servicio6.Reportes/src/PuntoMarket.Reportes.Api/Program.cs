using PuntoMarket.Reportes.Api.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AgregarAutenticacionKeycloak(builder.Configuration);
builder.Services.AddAuthorization();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/api/reportes/salud", () => Results.Ok(new { estado = "activo" })).AllowAnonymous();

app.Run();

// Permite a las pruebas de integración crear la aplicación con WebApplicationFactory.
public partial class Program;
