using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Reportes.Tests.MySql;

/// <summary>Los repositorios del Paso 1 contra MySQL real (transacción, upsert, anulación e idempotencia).</summary>
public class RepositoriosMySqlTests : BaseDeDatosDePrueba
{
    private static Comprobante Ejemplo(int ventaId = 12, string razon = "Juan Pérez", int lineas = 2)
    {
        var detalle = Enumerable.Range(1, lineas).Select(i => new LineaComprobante(i, $"Producto {i}", i, 10m, i * 10m)).ToList();
        var subtotal = detalle.Sum(l => l.Subtotal);
        return Comprobante.Crear(ventaId, $"V-{ventaId:0000}", new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc), "jperez",
            new ClienteComprobante(4, "1234567", razon), detalle, subtotal, 0.95m, subtotal - 0.95m).Value;
    }

    [FactSiHayMySql]
    public async Task Guarda_y_lee_el_comprobante_con_sus_lineas()
    {
        var repositorio = new MySqlComprobanteRepository(DataSource);

        await repositorio.GuardarAsync(Ejemplo(), default);
        var leido = await repositorio.ObtenerAsync(12, default);

        Assert.NotNull(leido);
        Assert.Equal("V-0012", leido!.NroComprobante);
        Assert.Equal("Juan Pérez", leido.Cliente.RazonSocial);
        Assert.Equal(new DateTime(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc), leido.Fecha);
        Assert.Equal(2, leido.Lineas.Count);
        Assert.Equal(new LineaComprobante(2, "Producto 2", 2, 10m, 20m), leido.Lineas[1]);
        Assert.Equal(0.95m, leido.Descuento);
        Assert.Equal(29.05m, leido.Total);
        Assert.Equal(EstadoComprobante.Confirmada, leido.Estado);
    }

    [FactSiHayMySql]
    public async Task Guardar_dos_veces_la_misma_venta_la_reemplaza_sin_duplicar_lineas()
    {
        var repositorio = new MySqlComprobanteRepository(DataSource);

        await repositorio.GuardarAsync(Ejemplo(lineas: 3), default);
        await repositorio.GuardarAsync(Ejemplo(razon: "Otro Nombre", lineas: 1), default);

        var leido = await repositorio.ObtenerAsync(12, default);
        Assert.Equal("Otro Nombre", leido!.Cliente.RazonSocial);
        Assert.Single(leido.Lineas);
    }

    [FactSiHayMySql]
    public async Task Obtener_una_venta_inexistente_devuelve_null()
    {
        Assert.Null(await new MySqlComprobanteRepository(DataSource).ObtenerAsync(999, default));
    }

    [FactSiHayMySql]
    public async Task Marcar_anulado_guarda_el_motivo_y_conserva_el_primero()
    {
        var repositorio = new MySqlComprobanteRepository(DataSource);
        await repositorio.GuardarAsync(Ejemplo(), default);

        Assert.True(await repositorio.MarcarAnuladoAsync(12, "Primer motivo", default));
        Assert.True(await repositorio.MarcarAnuladoAsync(12, "Segundo motivo", default));
        Assert.False(await repositorio.MarcarAnuladoAsync(999, "No existe", default));

        var leido = await repositorio.ObtenerAsync(12, default);
        Assert.Equal(EstadoComprobante.Anulada, leido!.Estado);
        Assert.Equal("Primer motivo", leido.MotivoAnulacion);
    }

    [FactSiHayMySql]
    public async Task Mensajes_procesados_recuerda_los_ids_y_marcar_dos_veces_no_falla()
    {
        var repositorio = new MySqlMensajesProcesadosRepository(DataSource, TimeProvider.System);

        Assert.False(await repositorio.YaProcesadoAsync("m-1", default));
        await repositorio.MarcarAsync("m-1", default);
        await repositorio.MarcarAsync("m-1", default);

        Assert.True(await repositorio.YaProcesadoAsync("m-1", default));
        Assert.False(await repositorio.YaProcesadoAsync("m-2", default));
    }

    [FactSiHayMySql]
    public async Task El_script_de_migracion_se_puede_ejecutar_otra_vez_sin_perder_datos()
    {
        var repositorio = new MySqlComprobanteRepository(DataSource);
        await repositorio.GuardarAsync(Ejemplo(), default);

        await using (var conexion = await DataSource.OpenConnectionAsync())
        await using (var script = new MySqlConnector.MySqlCommand(ReportesSql.LeerMigracionInicial(), conexion))
            await script.ExecuteNonQueryAsync();

        Assert.NotNull(await repositorio.ObtenerAsync(12, default));
    }
}
