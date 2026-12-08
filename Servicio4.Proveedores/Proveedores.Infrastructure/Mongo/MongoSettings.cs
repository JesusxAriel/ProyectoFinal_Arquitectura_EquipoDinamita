namespace Proveedores.Infrastructure.Mongo;

public sealed class MongoSettings
{
    public const string SectionName = "Mongo";

    public string ConnectionString { get; set; } = "mongodb://localhost:27017";
    public string DatabaseName { get; set; } = "proveedores_db";
    public string ProveedoresCollection { get; set; } = "proveedores";
    public bool InitializeOnStartup { get; set; } = true;
    public bool SeedEnabled { get; set; } = true;
}
