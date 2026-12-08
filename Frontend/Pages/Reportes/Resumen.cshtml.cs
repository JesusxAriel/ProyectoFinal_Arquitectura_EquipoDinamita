using System.Text.Json;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Reportes;

namespace PuntoMarket.Frontend.Pages.Reportes;

public sealed class ResumenModel(IReportesApiClient api) : PaginaCatalogo
{
    public ResumenReportesVm? Resumen { get; private set; }
    public string? ErrorReporte { get; private set; }

    public string EtiquetasProductosJson => JsonSerializer.Serialize(
        Resumen?.PorProducto.Select(x => x.Descripcion) ?? []);

    public string MontosProductosJson => JsonSerializer.Serialize(
        Resumen?.PorProducto.Select(x => x.Monto) ?? []);

    public string FechasDiasJson => JsonSerializer.Serialize(
        Resumen?.PorDia.Select(x => x.Fecha.ToString("dd/MM/yyyy")) ?? []);

    public string TotalesDiasJson => JsonSerializer.Serialize(
        Resumen?.PorDia.Select(x => x.Total) ?? []);

    public IReadOnlyList<ResumenCategoriaVm> Categorias => Resumen?.PorCategoria ?? [];

    public string EtiquetasCategoriasJson => JsonSerializer.Serialize(Categorias.Select(x => x.Categoria));

    public string MontosCategoriasJson => JsonSerializer.Serialize(Categorias.Select(x => x.Monto));

    public async Task OnGetAsync(CancellationToken ct)
    {
        var r = await api.ObtenerResumenAsync(ct);
        if (!r.Ok || r.Data is null)
        {
            ErrorReporte = MensajeApi(r) ?? "El servicio de reportes no está disponible en este momento.";
            return;
        }

        Resumen = r.Data;
    }
}