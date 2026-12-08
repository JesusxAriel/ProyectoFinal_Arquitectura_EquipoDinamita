namespace PuntoMarket.Reportes.Api.Security;

public static class PoliticasDeAutorizacion
{
    public const string ConsultarReportes = "ConsultarReportes";

    public const string RolAdministrador = "Administrador";
    public const string RolCajero = "Cajero";

    public static IServiceCollection AgregarAutorizacionReportes(this IServiceCollection servicios) =>
        servicios.AddAuthorization(opciones =>
            opciones.AddPolicy(ConsultarReportes, politica =>
                politica.RequireAuthenticatedUser().RequireRole(RolAdministrador, RolCajero)));
}
