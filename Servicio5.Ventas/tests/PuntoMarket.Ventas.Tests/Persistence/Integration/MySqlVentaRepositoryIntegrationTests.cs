using System.Data;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Domain.Descuentos;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Integration;

[Trait("Categoria", "IntegracionMySql")]
public sealed class MySqlVentaRepositoryIntegrationTests
{
    private static readonly DateTime Fecha = new(2026, 12, 8, 10, 30, 0, DateTimeKind.Utc);
    private const string Usuario = "caja.o'hara.ñ";

    [MySqlFact]
    public async Task Crea_una_linea_con_identidad_estado_importes_cliente_fechas_y_auditoria_exactos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Café ' ñ", 3, 9.50m));
        IVentaRepository repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        Assert.True(id > 0);
        Assert.Equal(0, venta.Id);
        await VerificarAlmacenadoAsync(bd, id, venta);
    }

    [MySqlFact]
    public async Task Crea_varias_lineas_en_la_misma_venta_y_recupera_su_orden_de_insercion()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Producto siete", 2, 123.45m), new(3, "Producto tres", 3, 7.89m));
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await VerificarAlmacenadoAsync(bd, id, venta);
        var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
        VerificarReconstruida(venta, recuperada, id);
        Assert.Equal(new[] { 7, 3 }, recuperada.Lineas.Select(l => l.ProductoId));
    }

    [MySqlFact]
    public async Task Conserva_el_snapshot_sin_generar_comprobante_normalizar_validar_negocio_ni_recalcular()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        // La hidratación admite snapshots históricos que no pasarían las reglas actuales.
        var venta = Snapshot("COMPROBANTE-ORIGINAL-'ñ", 123.45m, 7.89m,
            [DetalleVenta.Reconstruir(7, "  Descripción '); SELECT 1; -- ñ  ", 2, 5m),
             DetalleVenta.Reconstruir(7, "Mismo producto en otra línea histórica", 1, 2m)]);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await VerificarAlmacenadoAsync(bd, id, venta);
        var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
        VerificarReconstruida(venta, recuperada, id);
        Assert.Equal(115.56m, recuperada.Total);
        Assert.Equal(12m, recuperada.Lineas.Sum(l => l.Subtotal));
        Assert.Null(recuperada.MotivoAnulacion);
        Assert.Null(recuperada.UsuarioAnulacion);
        Assert.Null(recuperada.FechaAnulacion);
        Assert.Null(recuperada.UsuarioModificacion);
        Assert.Null(recuperada.FechaModificacion);
    }

    [MySqlFact]
    public async Task Fallo_en_el_segundo_detalle_revierte_cabecera_y_el_primer_detalle()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Snapshot("ROLLBACK-DETALLE", 10m, 0m,
            [DetalleVenta.Reconstruir(7, "Primera línea válida", 1, 9m),
             DetalleVenta.Reconstruir(3, "Cantidad rechazada por CHECK", 0, 1m)]);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var error = await Assert.ThrowsAsync<MySqlException>(() => repositorio.CrearPendienteAsync(venta, bd.Ct));
        Assert.Equal(3819, error.Number);
        Assert.Contains("CK_DetalleVenta_valores", error.Message);
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
        Assert.Equal(0L, await ContarAsync(bd, "DetalleVenta"));
        // La conexión posterior acredita que el rollback terminó y liberó los recursos.
        var id = await repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(9, "Nueva operación", 1, 1m)), bd.Ct);
        Assert.True(id > 0);
        Assert.Equal(1L, await ContarAsync(bd, "Venta"));
        Assert.Equal(1L, await ContarAsync(bd, "DetalleVenta"));
    }

    [MySqlFact]
    public async Task Comprobante_duplicado_no_deja_nuevas_cabeceras_ni_detalles_huerfanos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Uno", 2, 3m), new(3, "Dos", 1, 4m));
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        var error = await Assert.ThrowsAsync<MySqlException>(() => repositorio.CrearPendienteAsync(venta, bd.Ct));
        Assert.Equal(1062, error.Number);
        Assert.Equal(1L, await ContarAsync(bd, "Venta"));
        Assert.Equal(2L, await ContarAsync(bd, "DetalleVenta"));
        await VerificarAlmacenadoAsync(bd, id, venta);
    }

    [MySqlFact]
    public async Task Inserciones_concurrentes_asocian_cada_detalle_a_su_identidad_propia()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var ventas = Enumerable.Range(1, 4).Select(i => Snapshot($"CONCURRENTE-{i}", i, 0,
            [DetalleVenta.Reconstruir(i, $"Línea {i}", 1, i)])).ToArray();
        var ids = await Task.WhenAll(ventas.Select(v => repositorio.CrearPendienteAsync(v, bd.Ct)));
        Assert.Equal(4, ids.Distinct().Count());
        for (var i = 0; i < ids.Length; i++)
        {
            Assert.True(ids[i] > 0);
            await VerificarAlmacenadoAsync(bd, ids[i], ventas[i]);
        }
    }

    [MySqlFact]
    public async Task Reconstruye_los_cuatro_estados_y_sus_campos_opcionales_y_auditoria_UTC()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var original = Nueva(new NuevaLineaVenta(7, "Producto", 1, 10m));
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(original, bd.Ct);
        var modificacion = Fecha.AddHours(1);
        var anulacion = Fecha.AddHours(2);
        foreach (var (sql, estado) in new[]
        {
            ("PENDIENTE", EstadoVenta.Pendiente), ("CONFIRMADA", EstadoVenta.Confirmada),
            ("ANULADA", EstadoVenta.Anulada), ("CANCELADA", EstadoVenta.Cancelada)
        })
        {
            var modificada = estado != EstadoVenta.Pendiente;
            var anulada = estado == EstadoVenta.Anulada;
            await EjecutarAsync(bd, """
                UPDATE Venta SET estado = @estado, usuarioModificacion = @usuario,
                    fechaModificacion = @fecha, motivoAnulacion = @motivo,
                    usuarioAnulacion = @anulador, fechaAnulacion = @anulacion WHERE id = @id
                """, new MySqlParameter("@estado", sql), new MySqlParameter("@usuario", modificada ? Usuario : DBNull.Value),
                new MySqlParameter("@fecha", modificada ? modificacion : DBNull.Value),
                new MySqlParameter("@motivo", anulada ? "Corrección ' ñ" : DBNull.Value),
                new MySqlParameter("@anulador", anulada ? "admin.ñ" : DBNull.Value),
                new MySqlParameter("@anulacion", anulada ? anulacion : DBNull.Value), new MySqlParameter("@id", id));
            var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
            VerificarReconstruida(original, recuperada, id);
            Assert.Equal(estado, recuperada.Estado);
            Assert.Equal(modificada ? Usuario : null, recuperada.UsuarioModificacion);
            Assert.Equal(modificada ? modificacion : (DateTime?)null, recuperada.FechaModificacion);
            Assert.Equal(anulada ? "Corrección ' ñ" : null, recuperada.MotivoAnulacion);
            Assert.Equal(anulada ? "admin.ñ" : null, recuperada.UsuarioAnulacion);
            Assert.Equal(anulada ? anulacion : (DateTime?)null, recuperada.FechaAnulacion);
            if (modificada) Assert.Equal(DateTimeKind.Utc, recuperada.FechaModificacion!.Value.Kind);
            if (anulada) Assert.Equal(DateTimeKind.Utc, recuperada.FechaAnulacion!.Value.Kind);
        }
    }

    [MySqlFact]
    public async Task Venta_inexistente_devuelve_null()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        Assert.Null(await new MySqlVentaRepository(bd.Fabrica).ObtenerAsync(12345, bd.Ct));
    }

    [MySqlFact]
    public async Task Cabecera_historica_sin_lineas_se_hidrata_sin_validar_reglas_comerciales()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var venta = Nueva(new NuevaLineaVenta(7, "Línea", 1, 10m));
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await EjecutarAsync(bd, "DELETE FROM DetalleVenta WHERE idVenta = @id", new MySqlParameter("@id", id));
        var recuperada = Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct));
        Assert.Empty(recuperada.Lineas);
        Assert.Equal(venta.Subtotal, recuperada.Subtotal);
        Assert.Equal(venta.Total, recuperada.Total);
    }

    [MySqlFact]
    public async Task Total_almacenado_inconsistente_se_informa_sin_corregirlo_silenciosamente()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(7, "Producto", 1, 10m)), bd.Ct);
        await EjecutarAsync(bd, "UPDATE Venta SET montoTotal = @total WHERE id = @id", new MySqlParameter("@total", 999m), new MySqlParameter("@id", id));
        await Assert.ThrowsAsync<DataException>(() => repositorio.ObtenerAsync(id, bd.Ct));
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var consulta = new MySqlCommand("SELECT montoTotal FROM Venta WHERE id = @id", conexion);
        consulta.Parameters.AddWithValue("@id", id);
        Assert.Equal(999m, Convert.ToDecimal(await consulta.ExecuteScalarAsync(bd.Ct)));
    }

    [MySqlFact]
    public async Task Importes_no_representables_del_dominio_se_rechazan_sin_redondear_ni_insertar()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        foreach (var (precio, cantidad) in new[] { (1.001m, 1), (10000000000m, 1), (4999999999.99m, 3) })
        {
            var resultado = Venta.Crear(4, "123", "Cliente", [new(7, "Producto", cantidad, precio)], new SinDescuento(), Usuario, Fecha);
            Assert.True(resultado.IsOk); // Evidencia de la diferencia de precisión con el dominio.
            await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => repositorio.CrearPendienteAsync(resultado.Value, bd.Ct));
        }
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
        Assert.Equal(0L, await ContarAsync(bd, "DetalleVenta"));
    }

    [MySqlFact]
    public async Task Limite_exacto_DECIMAL_12_2_se_conserva_sin_desbordamiento()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Snapshot("LIMITE-DECIMAL", 9999999999.99m, 0m,
            [DetalleVenta.Reconstruir(7, "Producto", 1, 9999999999.99m)]);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var id = await repositorio.CrearPendienteAsync(venta, bd.Ct);
        await VerificarAlmacenadoAsync(bd, id, venta);
        VerificarReconstruida(venta, Assert.IsType<Venta>(await repositorio.ObtenerAsync(id, bd.Ct)), id);
    }

    [MySqlFact]
    public async Task Cancelacion_previa_se_propaga_en_creacion_y_recuperacion_sin_insertar()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(7, "Producto", 1, 1m)), cancelacion.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => repositorio.ObtenerAsync(1, cancelacion.Token));
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
        Assert.Equal(0L, await ContarAsync(bd, "DetalleVenta"));
    }

    [MySqlFact]
    public async Task Errores_reales_de_persistencia_se_propagan_en_ambos_metodos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync(inicializar: false);
        var repositorio = new MySqlVentaRepository(bd.Fabrica);
        var creacion = await Assert.ThrowsAsync<MySqlException>(() => repositorio.CrearPendienteAsync(Nueva(new NuevaLineaVenta(7, "Producto", 1, 1m)), bd.Ct));
        var lectura = await Assert.ThrowsAsync<MySqlException>(() => repositorio.ObtenerAsync(1, bd.Ct));
        Assert.Equal(1146, creacion.Number);
        Assert.Equal(1146, lectura.Number);
    }

    [MySqlFact]
    public async Task Crear_pendiente_no_convierte_silenciosamente_una_venta_confirmada()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        var venta = Nueva(new NuevaLineaVenta(7, "Producto", 1, 1m));
        Assert.True(venta.Confirmar(Usuario, Fecha.AddHours(1)).IsOk);
        await Assert.ThrowsAsync<ArgumentException>(() => new MySqlVentaRepository(bd.Fabrica).CrearPendienteAsync(venta, bd.Ct));
        Assert.Equal(0L, await ContarAsync(bd, "Venta"));
    }

    private static Venta Nueva(params NuevaLineaVenta[] lineas)
    {
        var resultado = Venta.Crear(4, "1234567", "Cliente ' ñ", lineas, new DescuentoEstandar(), Usuario, Fecha);
        Assert.True(resultado.IsOk, resultado.Error);
        return resultado.Value;
    }

    private static Venta Snapshot(string comprobante, decimal subtotal, decimal descuento, IReadOnlyList<DetalleVenta> lineas) =>
        Venta.Reconstruir(0, comprobante, 4, "1234567", "Cliente ' ñ", Fecha.AddDays(-1), subtotal, descuento,
            EstadoVenta.Pendiente, null, null, null, Usuario, Fecha, null, null, lineas);

    private static void VerificarReconstruida(Venta original, Venta recuperada, int id)
    {
        Assert.Equal(id, recuperada.Id);
        Assert.Equal(original.NroComprobante, recuperada.NroComprobante);
        Assert.Equal(original.IdCliente, recuperada.IdCliente);
        Assert.Equal(original.NitCiCliente, recuperada.NitCiCliente);
        Assert.Equal(original.RazonSocialCliente, recuperada.RazonSocialCliente);
        Assert.Equal(original.Fecha, recuperada.Fecha);
        Assert.Equal(DateTimeKind.Utc, recuperada.Fecha.Kind);
        Assert.Equal(original.Subtotal, recuperada.Subtotal);
        Assert.Equal(original.Descuento, recuperada.Descuento);
        Assert.Equal(original.Total, recuperada.Total);
        Assert.Equal(original.UsuarioCreacion, recuperada.UsuarioCreacion);
        Assert.Equal(original.FechaCreacion, recuperada.FechaCreacion);
        Assert.Equal(DateTimeKind.Utc, recuperada.FechaCreacion.Kind);
        Assert.Equal(original.Lineas.Select(l => (l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Subtotal)),
            recuperada.Lineas.Select(l => (l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Subtotal)));
    }

    private static async Task VerificarAlmacenadoAsync(BaseDatosVentasPrueba bd, int id, Venta venta)
    {
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using (var consulta = new MySqlCommand("SELECT * FROM Venta WHERE id = @id", conexion))
        {
            consulta.Parameters.AddWithValue("@id", id);
            await using var lector = await consulta.ExecuteReaderAsync(bd.Ct);
            Assert.True(await lector.ReadAsync(bd.Ct));
            Assert.Equal(venta.NroComprobante, lector.GetString("nroComprobante"));
            Assert.Equal(venta.IdCliente, lector.GetInt32("idCliente"));
            Assert.Equal(venta.NitCiCliente, lector.GetString("nitCiCliente"));
            Assert.Equal(venta.RazonSocialCliente, lector.GetString("razonSocialCliente"));
            Assert.Equal(venta.Fecha, lector.GetDateTime("fechaVenta"));
            Assert.Equal(venta.Subtotal, lector.GetDecimal("subtotal"));
            Assert.Equal(venta.Descuento, lector.GetDecimal("descuento"));
            Assert.Equal(venta.Total, lector.GetDecimal("montoTotal"));
            Assert.Equal("PENDIENTE", lector.GetString("estado"));
            Assert.Equal(venta.UsuarioCreacion, lector.GetString("usuarioCreacion"));
            Assert.Equal(venta.FechaCreacion, lector.GetDateTime("fechaCreacion"));
            foreach (var campo in new[] { "motivoAnulacion", "usuarioAnulacion", "fechaAnulacion", "usuarioModificacion", "fechaModificacion" })
                Assert.True(lector.IsDBNull(lector.GetOrdinal(campo)));
            Assert.False(await lector.ReadAsync(bd.Ct));
        }
        await using var detalles = new MySqlCommand("SELECT * FROM DetalleVenta WHERE idVenta = @id ORDER BY id", conexion);
        detalles.Parameters.AddWithValue("@id", id);
        await using var filas = await detalles.ExecuteReaderAsync(bd.Ct);
        foreach (var linea in venta.Lineas)
        {
            Assert.True(await filas.ReadAsync(bd.Ct));
            Assert.True(filas.GetInt32("id") > 0);
            Assert.Equal(id, filas.GetInt32("idVenta"));
            Assert.Equal(linea.ProductoId, filas.GetInt32("idProducto"));
            Assert.Equal(linea.Descripcion, filas.GetString("descripcion"));
            Assert.Equal(linea.Cantidad, filas.GetInt32("cantidad"));
            Assert.Equal(linea.PrecioUnitario, filas.GetDecimal("precioUnitario"));
            Assert.Equal(linea.Subtotal, filas.GetDecimal("subtotal"));
            Assert.Equal(venta.UsuarioCreacion, filas.GetString("usuarioCreacion"));
            Assert.Equal(venta.FechaCreacion, filas.GetDateTime("fechaCreacion"));
        }
        Assert.False(await filas.ReadAsync(bd.Ct));
    }

    private static async Task EjecutarAsync(BaseDatosVentasPrueba bd, string sql, params MySqlParameter[] parametros)
    {
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var comando = new MySqlCommand(sql, conexion);
        comando.Parameters.AddRange(parametros);
        await comando.ExecuteNonQueryAsync(bd.Ct);
    }

    private static async Task<long> ContarAsync(BaseDatosVentasPrueba bd, string tabla)
    {
        // Los identificadores SQL son constantes internas de estas pruebas, nunca datos externos.
        var sql = tabla switch
        {
            "Venta" => "SELECT COUNT(*) FROM Venta",
            "DetalleVenta" => "SELECT COUNT(*) FROM DetalleVenta",
            _ => throw new ArgumentOutOfRangeException(nameof(tabla))
        };
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using var comando = new MySqlCommand(sql, conexion);
        return Convert.ToInt64(await comando.ExecuteScalarAsync(bd.Ct));
    }
}
