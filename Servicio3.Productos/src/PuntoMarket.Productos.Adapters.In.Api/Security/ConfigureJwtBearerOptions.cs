using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace PuntoMarket.Productos.Adapters.In.Api.Security;

public sealed class ConfigureJwtBearerOptions(IOptions<AuthSettings> opciones) : IConfigureNamedOptions<JwtBearerOptions>
{
    public void Configure(string? name, JwtBearerOptions options)
    {
        if (name != JwtBearerDefaults.AuthenticationScheme) return;
        var s = opciones.Value;

        options.Authority = s.Authority;
        if (!string.IsNullOrWhiteSpace(s.MetadataAddress)) options.MetadataAddress = s.MetadataAddress;
        options.Audience = s.Audience;
        options.RequireHttpsMetadata = s.RequireHttpsMetadata;
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = s.UserIdClaim,
            RoleClaimType = ClaimTypes.Role
        };

        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = contexto =>
            {
                if (contexto.Principal?.Identity is ClaimsIdentity identidad)
                    KeycloakRolesClaimsMapper.Aplicar(identidad, s);
                return Task.CompletedTask;
            }
        };
    }

    public void Configure(JwtBearerOptions options) => Configure(JwtBearerDefaults.AuthenticationScheme, options);
}
