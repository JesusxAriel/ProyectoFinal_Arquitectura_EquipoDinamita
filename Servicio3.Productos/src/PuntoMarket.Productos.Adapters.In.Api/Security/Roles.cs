namespace PuntoMarket.Productos.Adapters.In.Api.Security;

public static class Roles
{
    public const string Administrador = "Administrador";
    public const string Cajero = "Cajero";
}

public static class Policies
{
    public const string Lectura = "ProductosLectura";
    public const string Gestion = "ProductosGestion";
    public const string Baja = "ProductosBaja";
}
