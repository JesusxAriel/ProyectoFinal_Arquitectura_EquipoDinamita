using PuntoMarket.Reportes.Application.Resumen;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Domain.Resumen;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Resumen;

public class ResumenServiceTests
{
    private readonly FakeConsultasResumen _consultas = new();
    private readonly ResumenService _servicio;

    public ResumenServiceTests() => _servicio = new ResumenService(_consultas, _consultas);

    [Fact]
    public async Task Sin_datos_devuelve_listas_vacias()
    {
        var r = await _servicio.ObtenerAsync(CancellationToken.None);

        Assert.Empty(r.PorProducto);
        Assert.Empty(r.PorDia);
    }

    [Fact]
    public async Task Pide_a_la_consulta_los_10_productos_del_contrato()
    {
        await _servicio.ObtenerAsync(CancellationToken.None);

        Assert.Equal(10, _consultas.LimitePedido);
    }

    [Fact]
    public async Task Mapea_los_datos_al_formato_del_contrato()
    {
        _consultas.Productos.Add(new FilaDeProducto(3, "Arroz 1 kg", 6, 57m));
        _consultas.Dias.Add(new PuntoDeTendencia(new DateOnly(2026, 12, 1), 59.5m));

        var r = await _servicio.ObtenerAsync(CancellationToken.None);

        Assert.Equal(new ProductoResumenDto(3, "Arroz 1 kg", 6, 57m), r.PorProducto.Single());
        Assert.Equal(new DiaResumenDto(new DateOnly(2026, 12, 1), 59.5m), r.PorDia.Single());
    }

    [Fact]
    public async Task Garantiza_el_orden_y_el_tope_aunque_la_consulta_los_ignore()
    {
        for (var id = 1; id <= 12; id++) _consultas.Productos.Add(new FilaDeProducto(id, $"Producto {id}", 1, id * 10m));
        _consultas.Dias.Add(new PuntoDeTendencia(new DateOnly(2026, 12, 3), 1m));
        _consultas.Dias.Add(new PuntoDeTendencia(new DateOnly(2026, 12, 1), 2m));

        var r = await _servicio.ObtenerAsync(CancellationToken.None);

        Assert.Equal(10, r.PorProducto.Count);
        Assert.Equal(12, r.PorProducto[0].ProductoId);
        Assert.Equal(3, r.PorProducto[^1].ProductoId);
        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3)], r.PorDia.Select(d => d.Fecha));
    }

    [Fact]
    public async Task Con_el_mismo_monto_desempata_por_id_de_producto()
    {
        _consultas.Productos.Add(new FilaDeProducto(9, "B", 1, 10m));
        _consultas.Productos.Add(new FilaDeProducto(2, "A", 1, 10m));

        var r = await _servicio.ObtenerAsync(CancellationToken.None);

        Assert.Equal([2, 9], r.PorProducto.Select(p => p.ProductoId));
    }
}

public class HoraBoliviaTests
{
    [Fact]
    public void Resta_cuatro_horas_a_una_fecha_en_UTC()
    {
        var local = HoraBolivia.DesdeUtc(new DateTime(2026, 12, 8, 2, 30, 0, DateTimeKind.Utc));

        Assert.Equal(new DateTime(2026, 12, 7, 22, 30, 0), local);
        Assert.Equal(DateTimeKind.Unspecified, local.Kind);
    }

    [Fact]
    public void Una_fecha_sin_tipo_se_trata_como_UTC()
    {
        Assert.Equal(new DateTime(2026, 12, 8, 6, 0, 0), HoraBolivia.DesdeUtc(new DateTime(2026, 12, 8, 10, 0, 0)));
    }
}
