using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PuntoMarket.Ventas.Api.Security;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Security;

public sealed class AutorizacionVentasTests
{
    [Theory]
    [InlineData(true, "Administrador", true, true)]
    [InlineData(true, "Cajero", true, false)]
    [InlineData(true, null, false, false)]
    [InlineData(true, "Desconocido", false, false)]
    [InlineData(true, "admin", false, false)]
    [InlineData(true, "administrador", false, false)]
    [InlineData(true, "cajero", false, false)]
    [InlineData(false, null, false, false)]
    [InlineData(false, "Administrador", false, false)]
    [InlineData(false, "Cajero", false, false)]
    public async Task Aplica_los_permisos_contractuales_con_las_politicas_registradas(
        bool autenticado, string? rol, bool puedeRegistrarYConsultar, bool puedeAnular)
    {
        using var proveedor = CrearProveedor();
        var autorizacion = proveedor.GetRequiredService<IAuthorizationService>();
        var claims = rol is null ? Array.Empty<Claim>() : [new Claim(ClaimTypes.Role, rol)];
        var usuario = new ClaimsPrincipal(new ClaimsIdentity(claims, autenticado ? "Bearer" : null));

        var operacion = await autorizacion.AuthorizeAsync(usuario, null, Policies.RegistrarYConsultar);
        var anulacion = await autorizacion.AuthorizeAsync(usuario, null, Policies.Anular);

        Assert.Equal(puedeRegistrarYConsultar, operacion.Succeeded);
        Assert.Equal(puedeAnular, anulacion.Succeeded);
    }

    [Fact]
    public async Task Usuario_con_ambos_roles_puede_realizar_ambas_operaciones()
    {
        using var proveedor = CrearProveedor();
        var autorizacion = proveedor.GetRequiredService<IAuthorizationService>();
        var usuario = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, "Administrador"),
            new Claim(ClaimTypes.Role, "Cajero")
        ], "Bearer"));

        var operacion = await autorizacion.AuthorizeAsync(usuario, null, Policies.RegistrarYConsultar);
        var anulacion = await autorizacion.AuthorizeAsync(usuario, null, Policies.Anular);

        Assert.True(operacion.Succeeded);
        Assert.True(anulacion.Succeeded);
    }

    [Fact]
    public void Registro_no_impone_una_politica_global_a_los_endpoints_anonimos()
    {
        using var proveedor = CrearProveedor();
        var opciones = proveedor.GetRequiredService<IOptions<AuthorizationOptions>>().Value;

        Assert.Null(opciones.FallbackPolicy);
    }

    private static ServiceProvider CrearProveedor()
    {
        var servicios = new ServiceCollection();
        servicios.AddLogging();
        servicios.AddRouting();
        servicios.AgregarAutorizacionVentas();
        return servicios.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
    }
}
