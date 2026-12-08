namespace PuntoMarket.Clientes.Domain.Creators;

public enum TipoCliente
{
    Estandar = 0,
    Generico = 1
}

public static class ClienteCreatorSelector
{
    private static readonly ClienteEstandarCreator Estandar = new();
    private static readonly ClienteGenericoCreator Generico = new();

    public static ClienteCreator Para(TipoCliente tipo) => tipo switch
    {
        TipoCliente.Generico => Generico,
        _ => Estandar
    };
}
