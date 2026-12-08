using PuntoMarket.Ventas.Api.Security;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Clientes;
using PuntoMarket.Ventas.Infrastructure.Outbox;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AgregarAutenticacionKeycloak(builder.Configuration);
builder.Services.AgregarAutorizacionVentas();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<IUsuarioActual, UsuarioActualHttp>();
builder.Services.AddVentasInfrastructure(builder.Configuration);
builder.Services.AddVentasMensajeria(builder.Configuration);
builder.Services.AddVentasClientes(builder.Configuration);
// Outbox: los eventos se guardan en la base y un despachador los publica. Va después de AddVentasMensajeria.
builder.Services.AddVentasOutbox();
// PENDIENTE (Ale): casos de uso. Hasta entonces los endpoints de /api/ventas responden error y no se deben
// publicar eventos de stock: el consumidor los rechazaría sin reencolar.
// builder.Services.AddVentasApplication();

var app = builder.Build();

app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapGet("/api/ventas/salud", () => Results.Ok(new { estado = "activo" })).AllowAnonymous();

app.Run();

// Permite a las pruebas de integración crear la aplicación con WebApplicationFactory.
public partial class Program;
