namespace Proveedores.Infrastructure.Integrations;

public sealed class ProductosApiSettings
{
    public const string SectionName = "ProductosApi";

    public bool Enabled { get; set; }
    public string BaseUrl { get; set; } = string.Empty;
    public int TimeoutSegundos { get; set; } = 5;

    public string RutaConteoActivos { get; set; } = "api/productos/proveedor/{proveedorId}/activos/conteo";
}
