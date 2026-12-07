using MySqlConnector;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

/// <summary>ADAPTER del puerto IComprobanteRepository sobre MySQL (SQL parametrizado, sin ORM).</summary>
public sealed class MySqlComprobanteRepository(MySqlDataSource dataSource) : IComprobanteRepository
{
    public async Task GuardarAsync(Comprobante c, CancellationToken ct)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(ct);
        await using var tx = await conexion.BeginTransactionAsync(ct);

        await using (var cabecera = new MySqlCommand("""
            INSERT INTO Comprobante (ventaId, nroComprobante, fecha, usuario, clienteId, nitCi, razonSocial,
                                     subtotal, descuento, total, estado, motivoAnulacion)
            VALUES (@ventaId, @nro, @fecha, @usuario, @clienteId, @nitCi, @razonSocial,
                    @subtotal, @descuento, @total, @estado, @motivo)
            ON DUPLICATE KEY UPDATE nroComprobante = VALUES(nroComprobante), fecha = VALUES(fecha),
                usuario = VALUES(usuario), clienteId = VALUES(clienteId), nitCi = VALUES(nitCi),
                razonSocial = VALUES(razonSocial), subtotal = VALUES(subtotal), descuento = VALUES(descuento),
                total = VALUES(total), estado = VALUES(estado), motivoAnulacion = VALUES(motivoAnulacion)
            """, conexion, tx))
        {
            cabecera.Parameters.AddWithValue("@ventaId", c.VentaId);
            cabecera.Parameters.AddWithValue("@nro", c.NroComprobante);
            cabecera.Parameters.AddWithValue("@fecha", c.Fecha);
            cabecera.Parameters.AddWithValue("@usuario", c.Usuario);
            cabecera.Parameters.AddWithValue("@clienteId", c.Cliente.Id);
            cabecera.Parameters.AddWithValue("@nitCi", c.Cliente.NitCi);
            cabecera.Parameters.AddWithValue("@razonSocial", c.Cliente.RazonSocial);
            cabecera.Parameters.AddWithValue("@subtotal", c.Subtotal);
            cabecera.Parameters.AddWithValue("@descuento", c.Descuento);
            cabecera.Parameters.AddWithValue("@total", c.Total);
            cabecera.Parameters.AddWithValue("@estado", EstadoASql(c.Estado));
            cabecera.Parameters.AddWithValue("@motivo", (object?)c.MotivoAnulacion ?? DBNull.Value);
            await cabecera.ExecuteNonQueryAsync(ct);
        }

        await using (var borrar = new MySqlCommand("DELETE FROM ComprobanteLinea WHERE ventaId = @ventaId", conexion, tx))
        {
            borrar.Parameters.AddWithValue("@ventaId", c.VentaId);
            await borrar.ExecuteNonQueryAsync(ct);
        }

        foreach (var l in c.Lineas)
        {
            await using var linea = new MySqlCommand("""
                INSERT INTO ComprobanteLinea (ventaId, productoId, descripcion, cantidad, precioUnitario, subtotal)
                VALUES (@ventaId, @productoId, @descripcion, @cantidad, @precio, @subtotal)
                """, conexion, tx);
            linea.Parameters.AddWithValue("@ventaId", c.VentaId);
            linea.Parameters.AddWithValue("@productoId", l.ProductoId);
            linea.Parameters.AddWithValue("@descripcion", l.Descripcion);
            linea.Parameters.AddWithValue("@cantidad", l.Cantidad);
            linea.Parameters.AddWithValue("@precio", l.PrecioUnitario);
            linea.Parameters.AddWithValue("@subtotal", l.Subtotal);
            await linea.ExecuteNonQueryAsync(ct);
        }

        await tx.CommitAsync(ct);
    }

    public async Task<Comprobante?> ObtenerAsync(int ventaId, CancellationToken ct)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(ct);

        await using var cmd = new MySqlCommand("""
            SELECT nroComprobante, fecha, usuario, clienteId, nitCi, razonSocial, subtotal, descuento, total, estado, motivoAnulacion
            FROM Comprobante WHERE ventaId = @ventaId
            """, conexion);
        cmd.Parameters.AddWithValue("@ventaId", ventaId);

        string nro, usuario, nitCi, razonSocial, estado;
        DateTime fecha;
        int clienteId;
        decimal subtotal, descuento, total;
        string? motivo;
        await using (var lector = await cmd.ExecuteReaderAsync(ct))
        {
            if (!await lector.ReadAsync(ct)) return null;
            nro = lector.GetString(0);
            fecha = DateTime.SpecifyKind(lector.GetDateTime(1), DateTimeKind.Utc);
            usuario = lector.GetString(2);
            clienteId = lector.GetInt32(3);
            nitCi = lector.GetString(4);
            razonSocial = lector.GetString(5);
            subtotal = lector.GetDecimal(6);
            descuento = lector.GetDecimal(7);
            total = lector.GetDecimal(8);
            estado = lector.GetString(9);
            motivo = lector.IsDBNull(10) ? null : lector.GetString(10);
        }

        var lineas = new List<LineaComprobante>();
        await using (var cmdLineas = new MySqlCommand(
            "SELECT productoId, descripcion, cantidad, precioUnitario, subtotal FROM ComprobanteLinea WHERE ventaId = @ventaId ORDER BY id",
            conexion))
        {
            cmdLineas.Parameters.AddWithValue("@ventaId", ventaId);
            await using var lector = await cmdLineas.ExecuteReaderAsync(ct);
            while (await lector.ReadAsync(ct))
                lineas.Add(new LineaComprobante(lector.GetInt32(0), lector.GetString(1), lector.GetInt32(2),
                    lector.GetDecimal(3), lector.GetDecimal(4)));
        }

        return Comprobante.Restaurar(ventaId, nro, fecha, usuario, new ClienteComprobante(clienteId, nitCi, razonSocial),
            lineas, subtotal, descuento, total, EstadoDesdeSql(estado), motivo);
    }

    public async Task<bool> MarcarAnuladoAsync(int ventaId, string motivo, CancellationToken ct)
    {
        await using var conexion = await dataSource.OpenConnectionAsync(ct);
        // Si ya estaba anulado se conserva el primer motivo, pero la venta cuenta como encontrada.
        await using var comando = new MySqlCommand("""
            UPDATE Comprobante
            SET motivoAnulacion = IF(estado = 'ANULADA', motivoAnulacion, @motivo), estado = 'ANULADA'
            WHERE ventaId = @ventaId
            """, conexion);
        comando.Parameters.AddWithValue("@ventaId", ventaId);
        comando.Parameters.AddWithValue("@motivo", motivo.Length > Comprobante.MotivoMaxLength ? motivo[..Comprobante.MotivoMaxLength] : motivo);
        // UseAffectedRows=false (valor por defecto de MySqlConnector): devuelve las filas encontradas, no solo las cambiadas.
        return await comando.ExecuteNonQueryAsync(ct) > 0;
    }

    private static string EstadoASql(EstadoComprobante estado) => estado == EstadoComprobante.Anulada ? "ANULADA" : "CONFIRMADA";

    private static EstadoComprobante EstadoDesdeSql(string estado) =>
        string.Equals(estado, "ANULADA", StringComparison.OrdinalIgnoreCase) ? EstadoComprobante.Anulada : EstadoComprobante.Confirmada;
}
