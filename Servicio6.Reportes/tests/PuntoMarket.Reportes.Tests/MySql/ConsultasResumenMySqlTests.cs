using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Reportes.Tests.MySql;

/// <summary>Las consultas del gráfico contra MySQL real: solo CONFIRMADA, día en hora de Bolivia, tope de 10.</summary>
public class ConsultasResumenMySqlTests : BaseDeDatosDePrueba
{
    private static Comprobante Crear(int ventaId, DateTime fechaUtc, params LineaComprobante[] lineas)
    {
        var subtotal = lineas.Sum(l => l.Subtotal);
        return Comprobante.Crear(ventaId, $"V-{ventaId:0000}", DateTime.SpecifyKind(fechaUtc, DateTimeKind.Utc), "jperez",
            new ClienteComprobante(4, "1234567", "Juan Pérez"), lineas, subtotal, 0m, subtotal).Value;
    }

    private static LineaComprobante Linea(int productoId, string descripcion, int cantidad, decimal precio) =>
        new(productoId, descripcion, cantidad, precio, cantidad * precio);

    private async Task SembrarEjemploAsync()
    {
        var repositorio = new MySqlComprobanteRepository(DataSource);
        // Dos ventas el 1/12 en Bolivia (la segunda ya es 2/12 en UTC), una el 3/12 y una anulada que no debe contar.
        await repositorio.GuardarAsync(Crear(1, new DateTime(2026, 12, 1, 14, 0, 0), Linea(3, "Arroz 1 kg", 2, 9.5m), Linea(7, "Aceite 1 l", 1, 12m)), default);
        await repositorio.GuardarAsync(Crear(2, new DateTime(2026, 12, 2, 1, 30, 0), Linea(3, "Arroz 1 kg", 3, 9.5m)), default);
        await repositorio.GuardarAsync(Crear(3, new DateTime(2026, 12, 3, 15, 0, 0), Linea(9, "Leche 1 l", 5, 4m), Linea(3, "Arroz 1 kg", 1, 9.5m)), default);
        await repositorio.GuardarAsync(Crear(4, new DateTime(2026, 12, 3, 16, 0, 0), Linea(7, "Aceite 1 l", 10, 12m)), default);
        await repositorio.MarcarAnuladoAsync(4, "Error de digitación", default);
    }

    [FactSiHayMySql]
    public async Task Productos_suma_las_lineas_repetidas_y_ordena_por_monto_sin_contar_anulados()
    {
        await SembrarEjemploAsync();

        var filas = await new MySqlConsultaProductosMasVendidos(DataSource).ConsultarAsync(10, default);

        Assert.Equal([3, 9, 7], filas.Select(f => f.IdProducto));
        Assert.Equal((6L, 57m), (filas[0].UnidadesVendidas, filas[0].MontoVendido));   // Arroz: 2 + 3 + 1 unidades
        Assert.Equal("Arroz 1 kg", filas[0].NombreProducto);
        Assert.Equal((5L, 20m), (filas[1].UnidadesVendidas, filas[1].MontoVendido));   // Leche
        Assert.Equal((1L, 12m), (filas[2].UnidadesVendidas, filas[2].MontoVendido));   // Aceite: la venta anulada (10 unidades) no cuenta
    }

    [FactSiHayMySql]
    public async Task Productos_se_limita_a_los_primeros_N_por_monto()
    {
        var repositorio = new MySqlComprobanteRepository(DataSource);
        var lineas = Enumerable.Range(100, 12).Select(id => Linea(id, $"Producto {id}", 1, id)).ToArray();
        await repositorio.GuardarAsync(Crear(1, new DateTime(2026, 12, 1, 14, 0, 0), lineas), default);

        var filas = await new MySqlConsultaProductosMasVendidos(DataSource).ConsultarAsync(10, default);

        Assert.Equal(10, filas.Count);
        Assert.Equal(Enumerable.Range(102, 10).Reverse(), filas.Select(f => f.IdProducto));
    }

    [FactSiHayMySql]
    public async Task Tendencia_agrupa_por_dia_de_Bolivia_ordena_por_fecha_y_no_cuenta_anulados()
    {
        await SembrarEjemploAsync();

        var puntos = await new MySqlConsultaTendenciaDeVentas(DataSource).ConsultarAsync(default);

        Assert.Equal([new DateOnly(2026, 12, 1), new DateOnly(2026, 12, 3)], puntos.Select(p => p.Fecha));
        Assert.Equal(59.5m, puntos[0].Monto);   // 31 + 28,5: la segunda venta fue a las 21:30 del 1/12 en Bolivia
        Assert.Equal(29.5m, puntos[1].Monto);   // 20 + 9,5; la anulada (120) no suma
    }

    [FactSiHayMySql]
    public async Task Sin_ventas_confirmadas_ambas_consultas_devuelven_listas_vacias()
    {
        var repositorio = new MySqlComprobanteRepository(DataSource);
        await repositorio.GuardarAsync(Crear(1, new DateTime(2026, 12, 1, 14, 0, 0), Linea(3, "Arroz 1 kg", 1, 9.5m)), default);
        await repositorio.MarcarAnuladoAsync(1, "Error", default);

        Assert.Empty(await new MySqlConsultaProductosMasVendidos(DataSource).ConsultarAsync(10, default));
        Assert.Empty(await new MySqlConsultaTendenciaDeVentas(DataSource).ConsultarAsync(default));
    }

    [FactSiHayMySql]
    public async Task Con_la_base_vacia_ambas_consultas_devuelven_listas_vacias()
    {
        Assert.Empty(await new MySqlConsultaProductosMasVendidos(DataSource).ConsultarAsync(10, default));
        Assert.Empty(await new MySqlConsultaTendenciaDeVentas(DataSource).ConsultarAsync(default));
    }
}
