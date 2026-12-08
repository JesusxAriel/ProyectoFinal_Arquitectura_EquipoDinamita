namespace PuntoMarket.Reportes.Infrastructure.Persistence;

public sealed class ReportesDbOptions
{
    public const string SectionName = "Reportes";

    public bool InitializeOnStartup { get; set; } = true;
}
