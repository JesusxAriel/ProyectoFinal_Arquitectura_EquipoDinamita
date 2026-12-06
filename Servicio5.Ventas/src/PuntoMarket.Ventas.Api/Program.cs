using PuntoMarket.Ventas.Api.Security;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AgregarAutenticacionKeycloak(builder.Configuration);
builder.Services.AddAuthorization();
// PARA INTEGRAR (cada persona entrega un método de extensión con este nombre; Ari descomenta al integrar):
// builder.Services.AddVentasApplication();                          // Ale
// builder.Services.AddVentasInfrastructure(builder.Configuration);  // Ori
// builder.Services.AddVentasMensajeria(builder.Configuration);      // Ori
// builder.Services.AddVentasClientes(builder.Configuration);        // Felipe
// builder.Services.AddVentasOutbox();                               // Ariel

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/api/ventas/salud", () => Results.Ok(new { estado = "activo" })).AllowAnonymous();

app.Run();

// Permite a las pruebas de integración crear la aplicación con WebApplicationFactory.
public partial class Program;
