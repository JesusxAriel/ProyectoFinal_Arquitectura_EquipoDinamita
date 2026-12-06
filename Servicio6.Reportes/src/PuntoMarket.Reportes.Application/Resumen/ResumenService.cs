using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.Resumen;

/// <summary>Formato de GET /api/reportes/resumen (docs/contratos/api-reportes.md).</summary>
public sealed record ProductoResumenDto(int ProductoId, string Descripcion, long Unidades, decimal Monto);

public sealed record DiaResumenDto(DateOnly Fecha, decimal Total);

public sealed record ResumenDto(IReadOnlyList<ProductoResumenDto> PorProducto, IReadOnlyList<DiaResumenDto> PorDia);

public interface IResumenService
{
    Task<ResumenDto> ObtenerAsync(CancellationToken ct);
}

/// <summary>Reporte 3: datos del gráfico, calculados solo con la copia local. Sin datos devuelve listas vacías.</summary>
public sealed class ResumenService(IConsultaProductosMasVendidos productos, IConsultaTendenciaDeVentas tendencia) : IResumenService
{
    public async Task<ResumenDto> ObtenerAsync(CancellationToken ct)
    {
        var masVendidos = await productos.ConsultarAsync(ResumenDeVentas.ProductosMaximos, ct);
        var porDia = await tendencia.ConsultarAsync(ct);

        // Se vuelve a ordenar y a limitar aquí para que el contrato se cumpla aunque cambie la consulta.
        var resumen = new ResumenDeVentas(
            masVendidos.OrderByDescending(p => p.MontoVendido).ThenBy(p => p.IdProducto).Take(ResumenDeVentas.ProductosMaximos).ToList(),
            porDia.OrderBy(d => d.Fecha).ToList());

        return new ResumenDto(
            resumen.PorProducto.Select(p => new ProductoResumenDto(p.IdProducto, p.NombreProducto, p.UnidadesVendidas, p.MontoVendido)).ToList(),
            resumen.PorDia.Select(d => new DiaResumenDto(d.Fecha, d.Monto)).ToList());
    }
}
