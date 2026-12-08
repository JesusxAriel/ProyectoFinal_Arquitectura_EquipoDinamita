using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;

namespace Proveedores.API.Security;

public static class AuthenticationExtensions
{
    public static IServiceCollection AddProveedoresAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AuthSettings>(configuration.GetSection(AuthSettings.SectionName));
        services.AddSingleton<IConfigureOptions<JwtBearerOptions>, ConfigureJwtBearerOptions>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();

        services.AddAuthorization(o =>
        {
            o.AddPolicy(Policies.Lectura, p => p.RequireAuthenticatedUser().RequireRole(Roles.Administrador, Roles.Cajero));
            o.AddPolicy(Policies.Escritura, p => p.RequireAuthenticatedUser().RequireRole(Roles.Administrador));
        });

        services.AddHttpContextAccessor();
        services.AddScoped<Proveedores.Application.Abstractions.ICurrentUser, HttpContextCurrentUser>();
        return services;
    }
}
