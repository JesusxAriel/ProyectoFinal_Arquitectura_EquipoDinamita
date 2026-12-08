namespace Proveedores.API.Security;

public static class Roles
{
    public const string Administrador = "Administrador";
    public const string Cajero = "Cajero";
}

public static class Policies
{
    public const string Lectura = "ProveedoresLectura";
    public const string Escritura = "ProveedoresEscritura";
}
