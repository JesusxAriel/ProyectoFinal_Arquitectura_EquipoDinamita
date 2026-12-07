using System.Data;
using System.Text.Json;
using MySql.Data.MySqlClient;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Integration;

[Trait("Categoria", "IntegracionMySql")]
public sealed class MySqlVentasIntegrationTests
{
    [MySqlFact]
    public async Task Abre_conexion_real_y_el_inicializador_registrado_crea_las_cinco_tablas()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync(inicializar: false);
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        Assert.Equal(ConnectionState.Open, conexion.State);
        Assert.Equal(0L, Convert.ToInt64(await Escalar(conexion,
            "SELECT COUNT(*) FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE()", bd.Ct)));

        await bd.InicializarAsync();

        Assert.Equal(new[] { "BitacoraSaga", "DetalleVenta", "Outbox", "ProcessedMessages", "Venta" },
            await LeerColumna(conexion, "SELECT TABLE_NAME FROM information_schema.TABLES WHERE TABLE_SCHEMA = DATABASE() ORDER BY TABLE_NAME", bd.Ct));
    }

    [MySqlFact]
    public async Task Todas_las_tablas_tienen_sus_claves_primarias_contractuales()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);

        var claves = await LeerColumna(conexion, """
            SELECT CONCAT(TABLE_NAME, ':', COLUMN_NAME) FROM information_schema.KEY_COLUMN_USAGE
            WHERE TABLE_SCHEMA = DATABASE() AND CONSTRAINT_NAME = 'PRIMARY'
            ORDER BY TABLE_NAME, ORDINAL_POSITION
            """, bd.Ct);

        Assert.Equal(new[] { "BitacoraSaga:id", "DetalleVenta:id", "Outbox:id", "ProcessedMessages:messageId", "Venta:id" }, claves);
    }

    [MySqlFact]
    public async Task La_unica_clave_foranea_es_local_y_rechaza_detalles_huerfanos_y_borrar_su_venta()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        var claves = await LeerColumna(conexion, """
            SELECT CONCAT(TABLE_NAME, ':', COLUMN_NAME, '->', REFERENCED_TABLE_NAME, ':', REFERENCED_COLUMN_NAME,
                ':', REFERENCED_TABLE_SCHEMA = TABLE_SCHEMA)
            FROM information_schema.KEY_COLUMN_USAGE
            WHERE TABLE_SCHEMA = DATABASE() AND REFERENCED_TABLE_NAME IS NOT NULL
            """, bd.Ct);
        Assert.Equal(new[] { "DetalleVenta:idVenta->Venta:id:1" }, claves);
        await EsperarError(1452, () => InsertarDetalle(conexion, int.MaxValue, bd.Ct));
        var ventaId = await InsertarVenta(conexion, bd.Ct);
        await InsertarDetalle(conexion, ventaId, bd.Ct);

        await EsperarError(1451, () => Ejecutar(conexion, "DELETE FROM Venta WHERE id = @id", bd.Ct, ("@id", ventaId)));
    }

    [MySqlFact]
    public async Task Rechaza_comprobantes_mensajes_procesados_y_mensajes_outbox_duplicados()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await InsertarVenta(conexion, bd.Ct);
        await EsperarError(1062, () => InsertarVenta(conexion, bd.Ct));
        const string procesado = "INSERT INTO ProcessedMessages (messageId, processedAt) VALUES ('mensaje-prueba', UTC_TIMESTAMP())";
        const string outbox = "INSERT INTO Outbox (mensajeId, routingKey, payload) VALUES ('mensaje-prueba', 'venta.creada', '{}')";
        await Ejecutar(conexion, procesado, bd.Ct);
        await Ejecutar(conexion, outbox, bd.Ct);

        await EsperarError(1062, () => Ejecutar(conexion, procesado, bd.Ct));
        await EsperarError(1062, () => Ejecutar(conexion, outbox, bd.Ct));
    }

    [MySqlFact]
    public async Task Subtotal_del_detalle_se_calcula_y_recalcula_automaticamente()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        var id = await InsertarVenta(conexion, bd.Ct);
        await InsertarDetalle(conexion, id, bd.Ct);

        Assert.Equal(28.50m, Convert.ToDecimal(await Escalar(conexion, "SELECT subtotal FROM DetalleVenta", bd.Ct)));
        await Ejecutar(conexion, "UPDATE DetalleVenta SET cantidad = 4", bd.Ct);
        Assert.Equal(38m, Convert.ToDecimal(await Escalar(conexion, "SELECT subtotal FROM DetalleVenta", bd.Ct)));
    }

    [MySqlFact]
    public async Task Venta_acepta_los_cuatro_estados_y_rechaza_un_estado_invalido_en_modo_estricto()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        var modo = Convert.ToString(await Escalar(conexion, "SELECT @@SESSION.sql_mode", bd.Ct))!;
        Assert.True(modo.Split(',').Any(m => m is "STRICT_TRANS_TABLES" or "STRICT_ALL_TABLES"),
            "La instancia de pruebas debe tener el modo SQL estricto habilitado, como MySQL 8.4 por defecto.");
        await InsertarVenta(conexion, bd.Ct);
        Assert.Equal("PENDIENTE", await Escalar(conexion, "SELECT estado FROM Venta", bd.Ct));
        foreach (var estado in new[] { "PENDIENTE", "CONFIRMADA", "ANULADA", "CANCELADA" })
        {
            await Ejecutar(conexion, "UPDATE Venta SET estado = @estado", bd.Ct, ("@estado", estado));
            Assert.Equal(estado, await Escalar(conexion, "SELECT estado FROM Venta", bd.Ct));
        }

        await EsperarError(1265, () => Ejecutar(conexion, "UPDATE Venta SET estado = 'DESCONOCIDO'", bd.Ct));
        Assert.Equal("CANCELADA", await Escalar(conexion, "SELECT estado FROM Venta", bd.Ct));
    }

    [MySqlFact]
    public async Task Rollback_revierte_cabecera_y_lineas_y_commit_conserva_los_datos()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        await using (var transaccion = (MySqlTransaction)await conexion.BeginTransactionAsync(bd.Ct))
        {
            var id = await InsertarVenta(conexion, bd.Ct, transaccion);
            await InsertarDetalle(conexion, id, bd.Ct, transaccion);
            await transaccion.RollbackAsync(bd.Ct);
        }
        Assert.Equal(0L, Convert.ToInt64(await Escalar(conexion, "SELECT COUNT(*) FROM Venta", bd.Ct)));
        Assert.Equal(0L, Convert.ToInt64(await Escalar(conexion, "SELECT COUNT(*) FROM DetalleVenta", bd.Ct)));
        await using (var transaccion = (MySqlTransaction)await conexion.BeginTransactionAsync(bd.Ct))
        {
            var id = await InsertarVenta(conexion, bd.Ct, transaccion);
            await InsertarDetalle(conexion, id, bd.Ct, transaccion);
            await transaccion.CommitAsync(bd.Ct);
        }
        await using var otra = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        Assert.Equal(1L, Convert.ToInt64(await Escalar(otra, "SELECT COUNT(*) FROM Venta", bd.Ct)));
        Assert.Equal(1L, Convert.ToInt64(await Escalar(otra, "SELECT COUNT(*) FROM DetalleVenta", bd.Ct)));
    }

    [MySqlFact]
    public async Task Reinicializar_dos_veces_conserva_los_datos_de_las_cinco_tablas()
    {
        await using var bd = await BaseDatosVentasPrueba.CrearAsync();
        await using var conexion = await bd.Fabrica.AbrirConexionAsync(bd.Ct);
        var id = await InsertarVenta(conexion, bd.Ct);
        await InsertarDetalle(conexion, id, bd.Ct);
        await Ejecutar(conexion, "INSERT INTO BitacoraSaga (idVenta, paso, estado, usuario, detalle) VALUES (@id, 'Prueba', 'Iniciado', 'integracion', 'dato conservado')", bd.Ct, ("@id", id));
        await Ejecutar(conexion, "INSERT INTO ProcessedMessages (messageId, processedAt) VALUES ('mensaje-prueba', UTC_TIMESTAMP())", bd.Ct);
        await Ejecutar(conexion, "INSERT INTO Outbox (mensajeId, routingKey, payload) VALUES ('mensaje-prueba', 'venta.creada', '{}')", bd.Ct);
        var tablas = new[] { "Venta", "DetalleVenta", "BitacoraSaga", "ProcessedMessages", "Outbox" };
        var originales = new Dictionary<string, string>();
        foreach (var tabla in tablas) originales[tabla] = await CapturarFila(conexion, tabla, bd.Ct);

        await bd.InicializarAsync();
        await bd.InicializarAsync();

        foreach (var tabla in tablas) Assert.Equal(originales[tabla], await CapturarFila(conexion, tabla, bd.Ct));
    }

    private static async Task<long> InsertarVenta(MySqlConnection conexion, CancellationToken ct, MySqlTransaction? transaccion = null)
    {
        await using var comando = new MySqlCommand("""
            INSERT INTO Venta (nroComprobante, idCliente, nitCiCliente, razonSocialCliente, usuarioCreacion)
            VALUES ('PRUEBA-001', 1, 'PRUEBA', 'Cliente de integración', 'integracion')
            """, conexion, transaccion);
        await comando.ExecuteNonQueryAsync(ct);
        return comando.LastInsertedId;
    }

    private static async Task InsertarDetalle(MySqlConnection conexion, long ventaId, CancellationToken ct, MySqlTransaction? transaccion = null)
    {
        await using var comando = new MySqlCommand("""
            INSERT INTO DetalleVenta (idVenta, idProducto, descripcion, cantidad, precioUnitario, usuarioCreacion)
            VALUES (@id, 3, 'Producto de integración', 3, 9.50, 'integracion')
            """, conexion, transaccion);
        comando.Parameters.AddWithValue("@id", ventaId);
        await comando.ExecuteNonQueryAsync(ct);
    }

    private static async Task Ejecutar(MySqlConnection conexion, string sql, CancellationToken ct, params (string Nombre, object Valor)[] parametros)
    {
        await using var comando = new MySqlCommand(sql, conexion);
        foreach (var (nombre, valor) in parametros) comando.Parameters.AddWithValue(nombre, valor);
        await comando.ExecuteNonQueryAsync(ct);
    }

    private static async Task<object?> Escalar(MySqlConnection conexion, string sql, CancellationToken ct)
    {
        await using var comando = new MySqlCommand(sql, conexion);
        return await comando.ExecuteScalarAsync(ct);
    }

    private static async Task<List<string>> LeerColumna(MySqlConnection conexion, string sql, CancellationToken ct)
    {
        await using var comando = new MySqlCommand(sql, conexion);
        await using var lector = await comando.ExecuteReaderAsync(ct);
        var valores = new List<string>();
        while (await lector.ReadAsync(ct)) valores.Add(lector.GetString(0));
        return valores;
    }

    private static async Task<string> CapturarFila(MySqlConnection conexion, string tabla, CancellationToken ct)
    {
        await using var comando = new MySqlCommand($"SELECT * FROM `{tabla}`", conexion);
        await using var lector = await comando.ExecuteReaderAsync(ct);
        Assert.True(await lector.ReadAsync(ct));
        var valores = new object[lector.FieldCount];
        lector.GetValues(valores);
        Assert.False(await lector.ReadAsync(ct));
        return JsonSerializer.Serialize(valores);
    }

    private static async Task EsperarError(int numero, Func<Task> accion)
    {
        var error = await Assert.ThrowsAsync<MySqlException>(accion);
        Assert.Equal(numero, error.Number);
    }
}
