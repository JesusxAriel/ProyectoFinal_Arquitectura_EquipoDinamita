using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using PuntoMarket.Ventas.Application.Ports.Comunes;

namespace PuntoMarket.Ventas.Api.Security;

public static class AutenticacionKeycloakExtensions
{
    public static IServiceCollection AgregarAutenticacionKeycloak(
        this IServiceCollection servicios, IConfiguration configuracion)
    {
        var opciones = configuracion.GetSection(JwtOpciones.Seccion).Get<JwtOpciones>() ?? new JwtOpciones();

        servicios
            .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(jwt =>
            {
                jwt.Authority = opciones.Authority;
                jwt.Audience = opciones.Audience;
                jwt.RequireHttpsMetadata = opciones.RequireHttpsMetadata;
                jwt.MapInboundClaims = false;
                jwt.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuerSigningKey = true,
                    ValidateIssuer = true,
                    ValidateAudience = true,
                    ValidateLifetime = true,
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ClockSkew = TimeSpan.FromSeconds(30)
                };
                jwt.Events = new JwtBearerEvents
                {
                    OnTokenValidated = contexto =>
                    {
                        var usernames = contexto.Principal?.FindAll("preferred_username").ToArray();
                        if (usernames is not { Length: 1 } || string.IsNullOrWhiteSpace(usernames[0].Value))
                        {
                            contexto.Fail("El token debe contener un único claim 'preferred_username' con un valor no vacío.");
                            return Task.CompletedTask;
                        }

                        if (contexto.Principal?.Identity is not ClaimsIdentity identidad)
                        {
                            contexto.Fail("El token no contiene una identidad de usuario válida.");
                            return Task.CompletedTask;
                        }

                        KeycloakRolesMapper.AgregarRoles(identidad);
                        return Task.CompletedTask;
                    }
                };
            });

        servicios.AddHttpContextAccessor();
        servicios.AddScoped<IUsuarioActual, UsuarioActualHttp>();
        return servicios;
    }
}
