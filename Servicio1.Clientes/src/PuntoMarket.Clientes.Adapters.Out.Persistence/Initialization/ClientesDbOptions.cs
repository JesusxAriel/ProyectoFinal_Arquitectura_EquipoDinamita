namespace PuntoMarket.Clientes.Adapters.Out.Persistence.Initialization;

public sealed class ClientesDbOptions
{
    public const string SectionName = "Clientes";

    public bool InitializeOnStartup { get; set; } = true;

    public bool SeedEnabled { get; set; } = true;

    public bool SeedGenericoEnabled { get; set; } = true;
}
