namespace PuntoMarket.Ventas.Application.UseCases;

public static class IdentificadorDeMensaje
{
    public static string Nuevo() => Guid.NewGuid().ToString();
}
