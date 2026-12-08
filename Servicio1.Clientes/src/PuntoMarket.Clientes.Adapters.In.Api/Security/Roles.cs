namespace PuntoMarket.Clientes.Adapters.In.Api.Security;

public static class Roles
{
    public const string Administrador = "Administrador";
    public const string Cajero = "Cajero";
}

public static class Policies
{
    public const string Lectura = "ClientesLectura";
    public const string Gestion = "ClientesGestion";
    public const string Baja = "ClientesBaja";
}
