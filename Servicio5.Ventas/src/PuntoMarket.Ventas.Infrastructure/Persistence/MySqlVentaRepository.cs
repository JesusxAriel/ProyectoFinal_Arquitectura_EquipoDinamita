using System.Data;
using System.Data.Common;
using MySql.Data.MySqlClient;
using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Infrastructure.Persistence;

/// <summary>Persiste la cabecera y las líneas sin ejecutar reglas comerciales ni Strategy.</summary>
/// <remarks>
/// Los importes deben ser representables exactamente en DECIMAL(12,2).
/// Las fechas se envían tal como las proporciona la entidad; el esquema DATETIME conserva
/// segundos, sin fracciones ni zona horaria. Al leer se restituye la convención UTC.
/// El registro en DI corresponde a un bloque posterior.
/// </remarks>
public sealed class MySqlVentaRepository : IVentaRepository
{
    private const decimal MaximoDecimalSql = 9999999999.99m;
    private readonly ConexionMySql conexiones;

    public MySqlVentaRepository(ConexionMySql conexiones)
    {
        ArgumentNullException.ThrowIfNull(conexiones);
        this.conexiones = conexiones;
    }

    public async Task<int> CrearPendienteAsync(Venta venta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(venta);
        ct.ThrowIfCancellationRequested();
        if (venta.Estado != EstadoVenta.Pendiente)
            throw new ArgumentException("Solo se puede crear una venta en estado Pendiente.", nameof(venta));
        ExigirPrecisionSql(venta.Subtotal, nameof(Venta.Subtotal));
        ExigirPrecisionSql(venta.Descuento, nameof(Venta.Descuento));
        ExigirPrecisionSql(venta.Total, nameof(Venta.Total));
        foreach (var linea in venta.Lineas)
        {
            ExigirPrecisionSql(linea.PrecioUnitario, nameof(DetalleVenta.PrecioUnitario));
            ExigirPrecisionSql(linea.Subtotal, nameof(DetalleVenta.Subtotal));
        }

        await using var conexion = await conexiones.AbrirConexionAsync(ct);
        await using var transaccion = (MySqlTransaction)await conexion.BeginTransactionAsync(ct);
        try
        {
            await using var cabecera = new MySqlCommand("""
                INSERT INTO Venta
                    (nroComprobante, idCliente, nitCiCliente, razonSocialCliente, fechaVenta,
                     subtotal, descuento, montoTotal, estado, usuarioCreacion, fechaCreacion)
                VALUES
                    (@nroComprobante, @idCliente, @nitCiCliente, @razonSocialCliente, @fechaVenta,
                     @subtotal, @descuento, @montoTotal, 'PENDIENTE', @usuarioCreacion, @fechaCreacion)
                """, conexion, transaccion);
            Agregar(cabecera, "@nroComprobante", MySqlDbType.VarChar, venta.NroComprobante);
            Agregar(cabecera, "@idCliente", MySqlDbType.Int32, venta.IdCliente);
            Agregar(cabecera, "@nitCiCliente", MySqlDbType.VarChar, venta.NitCiCliente);
            Agregar(cabecera, "@razonSocialCliente", MySqlDbType.VarChar, venta.RazonSocialCliente);
            Agregar(cabecera, "@fechaVenta", MySqlDbType.DateTime, venta.Fecha);
            Agregar(cabecera, "@subtotal", MySqlDbType.Decimal, venta.Subtotal);
            Agregar(cabecera, "@descuento", MySqlDbType.Decimal, venta.Descuento);
            Agregar(cabecera, "@montoTotal", MySqlDbType.Decimal, venta.Total);
            Agregar(cabecera, "@usuarioCreacion", MySqlDbType.VarChar, venta.UsuarioCreacion);
            Agregar(cabecera, "@fechaCreacion", MySqlDbType.DateTime, venta.FechaCreacion);
            await cabecera.ExecuteNonQueryAsync(ct);
            // LastInsertedId pertenece al INSERT ejecutado por este comando y esta conexión.
            var id = checked((int)cabecera.LastInsertedId);

            foreach (var linea in venta.Lineas)
            {
                await using var detalle = new MySqlCommand("""
                    INSERT INTO DetalleVenta
                        (idVenta, idProducto, descripcion, cantidad, precioUnitario, usuarioCreacion, fechaCreacion)
                    VALUES
                        (@idVenta, @idProducto, @descripcion, @cantidad, @precioUnitario, @usuarioCreacion, @fechaCreacion)
                    """, conexion, transaccion);
                Agregar(detalle, "@idVenta", MySqlDbType.Int32, id);
                Agregar(detalle, "@idProducto", MySqlDbType.Int32, linea.ProductoId);
                Agregar(detalle, "@descripcion", MySqlDbType.VarChar, linea.Descripcion);
                Agregar(detalle, "@cantidad", MySqlDbType.Int32, linea.Cantidad);
                Agregar(detalle, "@precioUnitario", MySqlDbType.Decimal, linea.PrecioUnitario);
                Agregar(detalle, "@usuarioCreacion", MySqlDbType.VarChar, venta.UsuarioCreacion);
                Agregar(detalle, "@fechaCreacion", MySqlDbType.DateTime, venta.FechaCreacion);
                await detalle.ExecuteNonQueryAsync(ct);
            }

            ct.ThrowIfCancellationRequested();
            await transaccion.CommitAsync(ct);
            return id;
        }
        catch (Exception error)
        {
            // La cancelación de la operación no debe impedir intentar el rollback.
            using var limpieza = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            try { await transaccion.RollbackAsync(limpieza.Token); }
            catch (Exception errorRollback)
            {
                throw new AggregateException("Falló la persistencia de la venta y no se pudo completar el rollback.", error, errorRollback);
            }
            throw;
        }
    }

    public async Task<Venta?> ObtenerAsync(int id, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        await using var conexion = await conexiones.AbrirConexionAsync(ct);
        await using var transaccion = (MySqlTransaction)await conexion.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        // Una sola lectura de InnoDB: cabecera y detalles pertenecen a la misma instantánea.
        await using var consulta = new MySqlCommand("""
            SELECT v.id, v.nroComprobante, v.idCliente, v.nitCiCliente, v.razonSocialCliente,
                   v.fechaVenta, v.subtotal, v.descuento, v.montoTotal, v.estado,
                   v.motivoAnulacion, v.usuarioAnulacion, v.fechaAnulacion,
                   v.usuarioCreacion, v.fechaCreacion, v.usuarioModificacion, v.fechaModificacion,
                   d.idProducto, d.descripcion, d.cantidad, d.precioUnitario
            FROM Venta AS v
            LEFT JOIN DetalleVenta AS d ON d.idVenta = v.id
            WHERE v.id = @id
            ORDER BY d.id
            """, conexion, transaccion);
        Agregar(consulta, "@id", MySqlDbType.Int32, id);
        Venta? venta = null;
        await using (var lector = await consulta.ExecuteReaderAsync(ct))
        {
            if (await lector.ReadAsync(ct))
            {
                var ventaId = lector.GetInt32(0);
                var comprobante = lector.GetString(1);
                var cliente = lector.GetInt32(2);
                var nit = lector.GetString(3);
                var razon = lector.GetString(4);
                var fecha = EnUtc(lector.GetDateTime(5));
                var subtotal = lector.GetDecimal(6);
                var descuento = lector.GetDecimal(7);
                var totalAlmacenado = lector.GetDecimal(8);
                var estado = LeerEstado(lector.GetString(9));
                var motivo = TextoOpcional(lector, 10);
                var usuarioAnulacion = TextoOpcional(lector, 11);
                var fechaAnulacion = FechaOpcional(lector, 12);
                var usuarioCreacion = lector.GetString(13);
                var fechaCreacion = EnUtc(lector.GetDateTime(14));
                var usuarioModificacion = TextoOpcional(lector, 15);
                var fechaModificacion = FechaOpcional(lector, 16);
                var lineas = new List<DetalleVenta>();
                do
                {
                    if (!lector.IsDBNull(17))
                        lineas.Add(DetalleVenta.Reconstruir(lector.GetInt32(17), lector.GetString(18),
                            lector.GetInt32(19), lector.GetDecimal(20)));
                } while (await lector.ReadAsync(ct));

                venta = Venta.Reconstruir(ventaId, comprobante, cliente, nit, razon, fecha,
                    subtotal, descuento, estado, motivo, usuarioAnulacion, fechaAnulacion,
                    usuarioCreacion, fechaCreacion, usuarioModificacion, fechaModificacion, lineas);
                if (venta.Total != totalAlmacenado)
                    throw new DataException("El montoTotal almacenado no coincide con Subtotal menos Descuento. No se modificaron los datos.");
            }
        }
        await transaccion.CommitAsync(ct);
        return venta;
    }

    public async Task<PaginaResultado<VentaResumenDto>> ListarAsync(ListarVentasQuery consulta, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        ct.ThrowIfCancellationRequested();
        if (consulta.Pagina <= 0)
            throw new ArgumentOutOfRangeException(nameof(consulta.Pagina), "La página debe ser positiva.");
        if (consulta.TamanoPagina <= 0)
            throw new ArgumentOutOfRangeException(nameof(consulta.TamanoPagina), "El tamaño de página debe ser positivo.");
        var estado = EstadoSqlListado(consulta.Estado);
        var desplazamiento = ((long)consulta.Pagina - 1) * consulta.TamanoPagina;
        const string filtro = " WHERE (@estado IS NULL OR estado = @estado)";

        await using var conexion = await conexiones.AbrirConexionAsync(ct);
        await using var transaccion = (MySqlTransaction)await conexion.BeginTransactionAsync(IsolationLevel.RepeatableRead, ct);
        // El COUNT establece la instantánea que también utilizará el SELECT de la página.
        await using var conteo = new MySqlCommand("SELECT COUNT(*) FROM Venta" + filtro, conexion, transaccion);
        Agregar(conteo, "@estado", MySqlDbType.VarChar, (object?)estado ?? DBNull.Value);
        var total = Convert.ToInt64(await conteo.ExecuteScalarAsync(ct));

        await using var listado = new MySqlCommand("""
            SELECT id, nroComprobante, fechaVenta, idCliente, razonSocialCliente,
                   montoTotal, estado, usuarioCreacion
            FROM Venta
            """ + filtro + " ORDER BY fechaVenta DESC, id DESC LIMIT @limite OFFSET @desplazamiento", conexion, transaccion);
        Agregar(listado, "@estado", MySqlDbType.VarChar, (object?)estado ?? DBNull.Value);
        Agregar(listado, "@limite", MySqlDbType.Int32, consulta.TamanoPagina);
        Agregar(listado, "@desplazamiento", MySqlDbType.Int64, desplazamiento);
        var items = new List<VentaResumenDto>();
        await using (var lector = await listado.ExecuteReaderAsync(ct))
        {
            while (await lector.ReadAsync(ct))
                items.Add(new VentaResumenDto(lector.GetInt32(0), lector.GetString(1), EnUtc(lector.GetDateTime(2)),
                    lector.GetInt32(3), lector.GetString(4), lector.GetDecimal(5),
                    LeerEstado(lector.GetString(6)).ToString(), lector.GetString(7)));
        }
        // División entera exacta, sin sumar al total ni usar aritmética de punto flotante.
        var totalPaginas = checked((int)(total / consulta.TamanoPagina + (total % consulta.TamanoPagina == 0 ? 0 : 1)));
        await transaccion.CommitAsync(ct);
        return new PaginaResultado<VentaResumenDto>(items, consulta.Pagina, consulta.TamanoPagina, total, totalPaginas);
    }

    /// <summary>Persiste el estado y su auditoría mediante una escritura condicional atómica.</summary>
    /// <remarks>
    /// Application valida la operación con el dominio. El origen del UPDATE protege la persistencia
    /// frente a una escritura incompatible que haya ganado la carrera; no sustituye esas reglas.
    /// Cero filas produce DBConcurrencyException: el puerto no distingue ausencia y conflicto.
    /// No se reintenta automáticamente ni se garantiza atomicidad con otros pasos de la saga.
    /// </remarks>
    public async Task CambiarEstadoAsync(int id, EstadoVenta estado, string usuario, string? motivo, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(usuario);
        var destino = EstadoSqlCambio(estado);
        var origen = estado switch
        {
            EstadoVenta.Confirmada or EstadoVenta.Cancelada => "PENDIENTE",
            EstadoVenta.Anulada => "CONFIRMADA",
            // Pendiente se introduce al crear; no hay una transición hacia él en el dominio.
            _ => throw new InvalidOperationException("No hay un estado de origen definido para persistir este cambio.")
        };
        var anular = estado == EstadoVenta.Anulada;
        var sql = anular ? """
            UPDATE Venta
            SET estado = @estado, usuarioModificacion = @usuario, fechaModificacion = UTC_TIMESTAMP(),
                motivoAnulacion = @motivo, usuarioAnulacion = @usuario, fechaAnulacion = UTC_TIMESTAMP()
            WHERE id = @id AND estado = @origen
            """ : """
            UPDATE Venta
            SET estado = @estado, usuarioModificacion = @usuario, fechaModificacion = UTC_TIMESTAMP()
            WHERE id = @id AND estado = @origen
            """;
        await using var conexion = await conexiones.AbrirConexionAsync(ct);
        await using var comando = new MySqlCommand(sql, conexion);
        Agregar(comando, "@id", MySqlDbType.Int32, id);
        Agregar(comando, "@estado", MySqlDbType.VarChar, destino);
        Agregar(comando, "@origen", MySqlDbType.VarChar, origen);
        Agregar(comando, "@usuario", MySqlDbType.VarChar, usuario);
        if (anular) Agregar(comando, "@motivo", MySqlDbType.VarChar, (object?)motivo ?? DBNull.Value);
        // UTC_TIMESTAMP() conserva segundos y devuelve el mismo instante en toda la sentencia.
        var filas = await comando.ExecuteNonQueryAsync(ct);
        if (filas != 1)
            throw new DBConcurrencyException("No se pudo actualizar la venta: no existe o su estado ya no coincide con el origen esperado.");
    }

    private static string EstadoSqlCambio(EstadoVenta estado) => estado switch
    {
        EstadoVenta.Pendiente => "PENDIENTE",
        EstadoVenta.Confirmada => "CONFIRMADA",
        EstadoVenta.Cancelada => "CANCELADA",
        EstadoVenta.Anulada => "ANULADA",
        _ => throw new ArgumentOutOfRangeException(nameof(estado), "El estado de venta no es válido.")
    };

    private static string? EstadoSqlListado(string? estado) => estado switch
    {
        null or "" => null,
        "Pendiente" => "PENDIENTE",
        "Confirmada" => "CONFIRMADA",
        "Anulada" => "ANULADA",
        "Cancelada" => "CANCELADA",
        _ => throw new ArgumentException("El estado debe ser uno de los estados contractuales.", nameof(estado))
    };

    private static void ExigirPrecisionSql(decimal valor, string campo)
    {
        if (valor < -MaximoDecimalSql || valor > MaximoDecimalSql || decimal.Round(valor, 2) != valor)
            throw new ArgumentOutOfRangeException(campo, "El importe no es representable exactamente en DECIMAL(12,2); no se redondeará ni truncará.");
    }

    private static void Agregar(MySqlCommand comando, string nombre, MySqlDbType tipo, object valor) =>
        comando.Parameters.Add(new MySqlParameter(nombre, tipo) { Value = valor });

    private static EstadoVenta LeerEstado(string estado) => estado switch
    {
        "PENDIENTE" => EstadoVenta.Pendiente,
        "CONFIRMADA" => EstadoVenta.Confirmada,
        "ANULADA" => EstadoVenta.Anulada,
        "CANCELADA" => EstadoVenta.Cancelada,
        _ => throw new DataException("La venta almacenada tiene un estado desconocido.")
    };

    private static DateTime EnUtc(DateTime fecha) => DateTime.SpecifyKind(fecha, DateTimeKind.Utc);
    private static string? TextoOpcional(DbDataReader lector, int posicion) => lector.IsDBNull(posicion) ? null : lector.GetString(posicion);
    private static DateTime? FechaOpcional(DbDataReader lector, int posicion) => lector.IsDBNull(posicion) ? null : EnUtc(lector.GetDateTime(posicion));
}
