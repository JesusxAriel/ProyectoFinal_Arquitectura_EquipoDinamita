namespace PuntoMarket.Ventas.Api.Security;

public static class AutorizacionVentasExtensions
{
    public static IServiceCollection AgregarAutorizacionVentas(this IServiceCollection servicios)
    {
        ArgumentNullException.ThrowIfNull(servicios);

        return servicios.AddAuthorization(opciones =>
        {
            opciones.AddPolicy(Policies.RegistrarYConsultar, politica =>
                politica.RequireAuthenticatedUser().RequireRole(Roles.Administrador, Roles.Cajero));
            opciones.AddPolicy(Policies.Anular, politica =>
                politica.RequireAuthenticatedUser().RequireRole(Roles.Administrador));
        });
    }
}
