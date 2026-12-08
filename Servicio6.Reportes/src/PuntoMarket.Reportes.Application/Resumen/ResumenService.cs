using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.Resumen;

public sealed record ProductoResumenDto(int ProductoId, string Descripcion, long Unidades, decimal Monto);

public sealed record DiaResumenDto(DateOnly Fecha, decimal Total);

public sealed record CategoriaResumenDto(string Categoria, long Unidades, decimal Monto);

public sealed record ResumenDto(
    IReadOnlyList<ProductoResumenDto> PorProducto,
    IReadOnlyList<DiaResumenDto> PorDia,
    IReadOnlyList<CategoriaResumenDto> PorCategoria,
    string? AvisoCategorias);

public interface IResumenService
{
    Task<ResumenDto> ObtenerAsync(CancellationToken ct);
}

public sealed class ResumenService(
    IConsultaProductosMasVendidos productos,
    IConsultaTendenciaDeVentas tendencia,
    IProductosClient catalogo) : IResumenService
{
    private const string SinCategoria = "Sin categoría";

    public async Task<ResumenDto> ObtenerAsync(CancellationToken ct)
    {
        var vendidos = await productos.ConsultarAsync(int.MaxValue, ct);
        var porDia = await tendencia.ConsultarAsync(ct);

        var resumen = new ResumenDeVentas(
            vendidos.OrderByDescending(p => p.MontoVendido).ThenBy(p => p.IdProducto).Take(ResumenDeVentas.ProductosMaximos).ToList(),
            porDia.OrderBy(d => d.Fecha).ToList());
        var (porCategoria, aviso) = await AgruparPorCategoriaAsync(vendidos, ct);

        return new ResumenDto(
            resumen.PorProducto.Select(p => new ProductoResumenDto(p.IdProducto, p.NombreProducto, p.UnidadesVendidas, p.MontoVendido)).ToList(),
            resumen.PorDia.Select(d => new DiaResumenDto(d.Fecha, d.Monto)).ToList(),
            porCategoria,
            aviso);
    }

    private async Task<(IReadOnlyList<CategoriaResumenDto> Filas, string? Aviso)> AgruparPorCategoriaAsync(
        IReadOnlyList<FilaDeProducto> vendidos, CancellationToken ct)
    {
        if (vendidos.Count == 0) return ([], null);

        var categorias = await catalogo.CategoriasDeAsync(vendidos.Select(p => p.IdProducto).ToList(), ct);
        if (categorias.IsFail) return ([], categorias.Error);

        var filas = vendidos
            .GroupBy(p => categorias.Value.GetValueOrDefault(p.IdProducto, SinCategoria))
            .Select(g => new CategoriaResumenDto(g.Key, g.Sum(p => p.UnidadesVendidas), g.Sum(p => p.MontoVendido)))
            .OrderByDescending(c => c.Monto)
            .ThenBy(c => c.Categoria)
            .ToList();
        return (filas, null);
    }
}
