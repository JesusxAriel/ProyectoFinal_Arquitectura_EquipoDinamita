namespace PuntoMarket.Reportes.Infrastructure.Persistence;

public sealed class ReportesDbOptions
{
    public const string SectionName = "Reportes";

    /// <summary>Ejecuta el script de Migrations al iniciar. Poner false si la base la administra otro proceso.</summary>
    public bool InitializeOnStartup { get; set; } = true;
}
