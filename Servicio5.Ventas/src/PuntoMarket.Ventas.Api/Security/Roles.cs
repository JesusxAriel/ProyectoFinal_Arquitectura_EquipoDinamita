namespace PuntoMarket.Ventas.Api.Security;

public static class Roles
{
    public const string Administrador = "Administrador";
    public const string Cajero = "Cajero";
}

public static class Policies
{
    public const string RegistrarYConsultar = "VentasRegistrarYConsultar";
    public const string Anular = "VentasAnular";
}
