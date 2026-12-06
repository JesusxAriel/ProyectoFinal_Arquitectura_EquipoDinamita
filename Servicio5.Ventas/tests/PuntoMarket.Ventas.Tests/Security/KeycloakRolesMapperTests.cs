using System.Security.Claims;
using PuntoMarket.Ventas.Api.Security;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Security;

public sealed class KeycloakRolesMapperTests
{
    [Theory]
    [InlineData("Administrador")]
    [InlineData("Cajero")]
    public void Agrega_el_rol_oficial_y_es_reconocido_por_IsInRole(string rol)
    {
        var identidad = CrearIdentidad($$"""{"roles":["{{rol}}"]}""");

        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Equal(rol, Assert.Single(Roles(identidad)));
        var usuario = new ClaimsPrincipal(identidad);
        Assert.True(usuario.IsInRole(rol));
        Assert.False(usuario.IsInRole(rol == "Administrador" ? "Cajero" : "Administrador"));
    }

    [Fact]
    public void Agrega_ambos_roles_oficiales()
    {
        var identidad = CrearIdentidad("""{"roles":["Administrador","Cajero"]}""");

        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Equal(new[] { "Administrador", "Cajero" }, Roles(identidad));
        var usuario = new ClaimsPrincipal(identidad);
        Assert.True(usuario.IsInRole("Administrador"));
        Assert.True(usuario.IsInRole("Cajero"));
    }

    [Theory]
    [InlineData("""{"roles":["Desconocido","admin","administrador","cajero","ADMINISTRADOR"]}""")]
    [InlineData("""{"roles":[""," "," Administrador","Cajero "]}""")]
    [InlineData("""{"roles":[]}""")]
    public void Ignora_roles_desconocidos_vacios_o_con_nombres_distintos(string json)
    {
        var identidad = CrearIdentidad(json);

        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Empty(Roles(identidad));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("no es JSON")]
    [InlineData("{")]
    [InlineData("""{"roles":["Administrador",]}""")]
    [InlineData("[]")]
    [InlineData("null")]
    [InlineData("123")]
    [InlineData("true")]
    [InlineData("\"Administrador\"")]
    [InlineData("{}")]
    [InlineData("""{"roles":null}""")]
    [InlineData("""{"roles":"Administrador"}""")]
    [InlineData("""{"roles":{}}""")]
    [InlineData("""{"roles":42}""")]
    [InlineData("""{"roles":false}""")]
    public void Claim_ausente_o_estructura_invalida_no_lanza_ni_agrega_roles(string? json)
    {
        var identidad = CrearIdentidad(json);

        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Empty(Roles(identidad));
    }

    [Fact]
    public void Arreglo_mixto_conserva_solo_las_cadenas_de_roles_oficiales()
    {
        var identidad = CrearIdentidad("""
            {"roles":[123,true,false,null,{},["Administrador"],"", "Otro","Cajero","Administrador"]}
            """);

        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Equal(new[] { "Cajero", "Administrador" }, Roles(identidad));
    }

    [Fact]
    public void No_agrega_roles_desde_otras_propiedades_o_claims()
    {
        var identidad = CrearIdentidad("""{"otro":["Administrador"]}""");
        identidad.AddClaim(new Claim("roles", "Administrador"));
        identidad.AddClaim(new Claim("resource_access", """{"ventas-api":{"roles":["Administrador"]}}"""));

        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Empty(Roles(identidad));
        Assert.False(new ClaimsPrincipal(identidad).IsInRole("Administrador"));
    }

    [Fact]
    public void Roles_duplicados_y_ejecuciones_repetidas_no_duplican_claims()
    {
        var identidad = CrearIdentidad("""{"roles":["Administrador","Administrador","Cajero","Cajero"]}""");

        KeycloakRolesMapper.AgregarRoles(identidad);
        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Equal(new[] { "Administrador", "Cajero" }, Roles(identidad));
    }

    [Fact]
    public void Respeta_el_tipo_de_claim_de_rol_y_los_claims_preexistentes()
    {
        var identidad = new ClaimsIdentity("Bearer", ClaimTypes.Name, "rol_ventas");
        identidad.AddClaim(new Claim("realm_access", """{"roles":["Administrador","Cajero"]}"""));
        var administrador = new Claim(identidad.RoleClaimType, "Administrador");
        identidad.AddClaim(administrador);
        var administradorPreexistente = Assert.Single(identidad.FindAll(identidad.RoleClaimType));
        identidad.AddClaim(new Claim("preferred_username", "caja.prueba"));

        KeycloakRolesMapper.AgregarRoles(identidad);
        KeycloakRolesMapper.AgregarRoles(identidad);

        Assert.Equal(new[] { "Administrador", "Cajero" }, Roles(identidad));
        var administradorConservado = Assert.Single(identidad.FindAll(identidad.RoleClaimType),
            claim => claim.Value == "Administrador");
        Assert.Same(administradorPreexistente, administradorConservado);
        Assert.Equal("rol_ventas", administradorConservado.Type);
        Assert.Equal("Administrador", administradorConservado.Value);
        Assert.Equal("caja.prueba", identidad.FindFirst("preferred_username")?.Value);
        Assert.Empty(identidad.FindAll(ClaimTypes.Role));
        var usuario = new ClaimsPrincipal(identidad);
        Assert.True(usuario.IsInRole("Administrador"));
        Assert.True(usuario.IsInRole("Cajero"));
    }

    private static ClaimsIdentity CrearIdentidad(string? json)
    {
        var identidad = new ClaimsIdentity("Bearer");
        if (json is not null)
            identidad.AddClaim(new Claim("realm_access", json));
        return identidad;
    }

    private static string[] Roles(ClaimsIdentity identidad) =>
        identidad.FindAll(identidad.RoleClaimType).Select(claim => claim.Value).ToArray();
}
