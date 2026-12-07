using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using PuntoMarket.Ventas.Api.Security;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Security;

public sealed class AutenticacionKeycloakTests
{
    private const string Emisor = "https://identidad.pruebas/realms/puntomarket";
    private const string Audiencia = "ventas-api";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Configura_las_validaciones_y_conserva_las_opciones_del_proveedor(bool exigirHttps)
    {
        using var entorno = new EntornoJwt(exigirHttps);
        var opciones = entorno.Opciones;
        Assert.Equal(Emisor, opciones.Authority);
        Assert.Equal(Audiencia, opciones.Audience);
        Assert.Equal(Audiencia, opciones.TokenValidationParameters.ValidAudience);
        Assert.Equal(exigirHttps, opciones.RequireHttpsMetadata);
        Assert.False(opciones.MapInboundClaims);
        var validacion = opciones.TokenValidationParameters;
        Assert.True(validacion.ValidateIssuerSigningKey);
        Assert.True(validacion.ValidateIssuer);
        Assert.True(validacion.ValidateAudience);
        Assert.True(validacion.ValidateLifetime);
        Assert.True(validacion.RequireSignedTokens);
        Assert.True(validacion.RequireExpirationTime);
        Assert.Equal(TimeSpan.FromSeconds(30), validacion.ClockSkew);
        Assert.Equal(ServiceLifetime.Scoped,
            Assert.Single(entorno.Servicios, s => s.ServiceType == typeof(IUsuarioActual)).Lifetime);
    }

    [Fact]
    public async Task Token_valido_permite_auditoria_y_conserva_el_mapeo_de_roles()
    {
        using var entorno = new EntornoJwt();
        var resultado = await entorno.AutenticarAsync(entorno.CrearToken());

        Assert.True(resultado.Succeeded, resultado.Failure?.ToString());
        var usuario = Assert.IsType<ClaimsPrincipal>(resultado.Principal);
        Assert.True(usuario.IsInRole("Administrador"));
        Assert.True(usuario.IsInRole("Cajero"));
        Assert.False(usuario.IsInRole("Otro"));
        Assert.Equal("identificador-prueba", usuario.FindFirst("sub")?.Value);
        Assert.Null(usuario.FindFirst(ClaimTypes.NameIdentifier));
        KeycloakRolesMapper.AgregarRoles((ClaimsIdentity)usuario.Identity!);
        Assert.Equal(2, usuario.FindAll(ClaimTypes.Role).Count());

        using var alcance = entorno.Proveedor.CreateScope();
        var accesor = alcance.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var anterior = accesor.HttpContext;
        try
        {
            accesor.HttpContext = new DefaultHttpContext { User = usuario };
            var actual = alcance.ServiceProvider.GetRequiredService<IUsuarioActual>();
            Assert.Same(actual, alcance.ServiceProvider.GetRequiredService<IUsuarioActual>());
            Assert.Equal("caja.prueba", actual.Username);
            using var otroAlcance = entorno.Proveedor.CreateScope();
            Assert.NotSame(actual, otroAlcance.ServiceProvider.GetRequiredService<IUsuarioActual>());
        }
        finally
        {
            accesor.HttpContext = anterior;
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\r\n")]
    public async Task Username_ausente_o_vacio_rechaza_la_autenticacion_con_401(string? username)
    {
        using var entorno = new EntornoJwt();
        var claims = username is null ? Array.Empty<Claim>() : [new Claim("preferred_username", username)];

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(usernames: claims));

        Assert.False(resultado.Succeeded);
        Assert.Contains("preferred_username", resultado.Failure?.Message);
    }

    [Theory]
    [InlineData("caja.prueba")]
    [InlineData("otra.caja")]
    [InlineData("")]
    public async Task Username_duplicado_se_rechaza_aunque_los_valores_sean_iguales(string segundo)
    {
        using var entorno = new EntornoJwt();
        var token = entorno.CrearToken(usernames:
        [
            new Claim("preferred_username", "caja.prueba"),
            new Claim("preferred_username", segundo)
        ]);

        var resultado = await entorno.AutenticarAsync(token);

        Assert.False(resultado.Succeeded);
        Assert.Contains("preferred_username", resultado.Failure?.Message);
    }

    [Fact]
    public async Task Firma_con_una_clave_distinta_se_rechaza()
    {
        using var entorno = new EntornoJwt();
        using var otraClave = RSA.Create(2048);
        var credenciales = new SigningCredentials(new RsaSecurityKey(otraClave) { KeyId = "prueba" }, SecurityAlgorithms.RsaSha256);

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(credenciales: credenciales));

        Assert.False(resultado.Succeeded);
        Assert.IsAssignableFrom<SecurityTokenException>(resultado.Failure);
    }

    [Fact]
    public async Task Token_sin_firma_se_rechaza()
    {
        using var entorno = new EntornoJwt();

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(firmado: false));

        Assert.False(resultado.Succeeded);
        Assert.IsAssignableFrom<SecurityTokenException>(resultado.Failure);
    }

    [Theory]
    [InlineData("productos-api")]
    [InlineData(null)]
    public async Task Audiencia_incorrecta_o_ausente_se_rechaza(string? audiencia)
    {
        using var entorno = new EntornoJwt();

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(audiencia: audiencia));

        Assert.False(resultado.Succeeded);
        Assert.IsType<SecurityTokenInvalidAudienceException>(resultado.Failure);
    }

    [Fact]
    public async Task Emisor_incorrecto_se_rechaza_aunque_la_firma_sea_valida()
    {
        using var entorno = new EntornoJwt();

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(emisor: "https://otro.pruebas/realms/otro"));

        Assert.False(resultado.Succeeded);
        Assert.IsType<SecurityTokenInvalidIssuerException>(resultado.Failure);
    }

    [Fact]
    public async Task Token_expirado_fuera_de_la_tolerancia_se_rechaza()
    {
        using var entorno = new EntornoJwt();

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(expira: DateTime.UtcNow.AddMinutes(-2)));

        Assert.False(resultado.Succeeded);
        Assert.IsType<SecurityTokenExpiredException>(resultado.Failure);
    }

    [Fact]
    public async Task Token_sin_expiracion_se_rechaza()
    {
        using var entorno = new EntornoJwt();

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(incluirExpiracion: false));

        Assert.False(resultado.Succeeded);
        Assert.IsType<SecurityTokenNoExpirationException>(resultado.Failure);
    }

    [Fact]
    public async Task Token_no_vigente_fuera_de_la_tolerancia_se_rechaza()
    {
        using var entorno = new EntornoJwt();

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(desde: DateTime.UtcNow.AddMinutes(2)));

        Assert.False(resultado.Succeeded);
        Assert.IsType<SecurityTokenNotYetValidException>(resultado.Failure);
    }

    [Fact]
    public async Task Token_expirado_dentro_de_la_tolerancia_de_30_segundos_se_acepta()
    {
        using var entorno = new EntornoJwt();

        var resultado = await entorno.AutenticarAsync(entorno.CrearToken(expira: DateTime.UtcNow.AddSeconds(-5)));

        Assert.True(resultado.Succeeded, resultado.Failure?.ToString());
    }

    private sealed class EntornoJwt : IDisposable
    {
        private readonly RSA clave = RSA.Create(2048);
        private readonly SigningCredentials credenciales;
        public ServiceCollection Servicios { get; } = new();
        public ServiceProvider Proveedor { get; }
        public JwtBearerOptions Opciones => Proveedor.GetRequiredService<IOptionsMonitor<JwtBearerOptions>>().Get(JwtBearerDefaults.AuthenticationScheme);

        public EntornoJwt(bool exigirHttps = true)
        {
            var llave = new RsaSecurityKey(clave) { KeyId = "prueba" };
            credenciales = new SigningCredentials(llave, SecurityAlgorithms.RsaSha256);
            var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Authentication:Jwt:Authority"] = Emisor,
                ["Authentication:Jwt:Audience"] = Audiencia,
                ["Authentication:Jwt:RequireHttpsMetadata"] = exigirHttps.ToString()
            }).Build();
            Servicios.AddLogging();
            Servicios.AgregarAutenticacionKeycloak(configuracion);
            Servicios.Configure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, opciones =>
            {
                var metadatos = new OpenIdConnectConfiguration { Issuer = Emisor };
                metadatos.SigningKeys.Add(new RsaSecurityKey(clave.ExportParameters(false)) { KeyId = "prueba" });
                opciones.Configuration = metadatos;
                opciones.BackchannelHttpHandler = new RechazarRedHandler();
            });
            Proveedor = Servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });
        }

        public string CrearToken(IEnumerable<Claim>? usernames = null, string? audiencia = Audiencia,
            string emisor = Emisor, DateTime? expira = null, DateTime? desde = null,
            bool incluirExpiracion = true, bool firmado = true, SigningCredentials? credenciales = null)
        {
            var claims = new List<Claim> { new("sub", "identificador-prueba") };
            claims.AddRange(usernames ?? [new Claim("preferred_username", "caja.prueba")]);
            var token = new JwtSecurityToken(emisor, audiencia, claims,
                desde ?? DateTime.UtcNow.AddMinutes(-10),
                incluirExpiracion ? expira ?? DateTime.UtcNow.AddMinutes(5) : null,
                firmado ? credenciales ?? this.credenciales : null);
            token.Payload["realm_access"] = new Dictionary<string, object>
            {
                ["roles"] = new[] { "Administrador", "Cajero", "Otro" }
            };
            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        public async Task<AuthenticateResult> AutenticarAsync(string token)
        {
            using var alcance = Proveedor.CreateScope();
            var contexto = new DefaultHttpContext { RequestServices = alcance.ServiceProvider };
            contexto.Request.Headers.Authorization = $"Bearer {token}";
            var resultado = await contexto.AuthenticateAsync();
            if (!resultado.Succeeded)
            {
                Assert.NotNull(resultado.Failure);
                await contexto.ChallengeAsync();
                Assert.Equal(StatusCodes.Status401Unauthorized, contexto.Response.StatusCode);
            }
            return resultado;
        }

        public void Dispose()
        {
            Proveedor.Dispose();
            clave.Dispose();
        }
    }

    private sealed class RechazarRedHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new InvalidOperationException("Las pruebas JWT no deben realizar solicitudes de red.");
    }
}
