using Npgsql;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Adapters.Out.Persistence;

public sealed class PostgresStockRepository : IStockRepository
{
    private readonly NpgsqlDataSource source;

    public PostgresStockRepository(NpgsqlDataSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        this.source = source;
    }

    public async Task<Result> DescontarAsync(IReadOnlyList<LineaStock> lineas, string usuario, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuario);
        ct.ThrowIfCancellationRequested();
        var preparadas = Preparar(lineas, ct);
        if (preparadas.IsFailure) return Result.Failure(preparadas.Error);

        await using var conexion = await source.OpenConnectionAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        foreach (var linea in preparadas.Value)
        {
            await using var descontar = new NpgsqlCommand("""
                UPDATE producto SET stock=stock-@cantidad,id_usuario_actualizacion=@usuario,fecha_actualizacion=now()
                WHERE id=@id AND esta_activo AND stock>=@cantidad
                """, conexion, transaccion);
            descontar.Parameters.AddWithValue("id", linea.ProductoId);
            descontar.Parameters.AddWithValue("cantidad", linea.Cantidad);
            descontar.Parameters.AddWithValue("usuario", usuario);
            if (await descontar.ExecuteNonQueryAsync(ct) == 1) continue;

            return Result.Failure(await ExplicarRechazoAsync(conexion, transaccion, linea.ProductoId, ct));
        }
        await transaccion.CommitAsync(ct);
        return Result.Success();
    }

    public async Task RestaurarAsync(IReadOnlyList<LineaStock> lineas, string usuario, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(usuario);
        ct.ThrowIfCancellationRequested();
        var preparadas = Preparar(lineas, ct);
        if (preparadas.IsFailure) throw new ArgumentException(preparadas.Error.Message, nameof(lineas));

        await using var conexion = await source.OpenConnectionAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        foreach (var linea in preparadas.Value)
        {
            await using var restaurar = new NpgsqlCommand("""
                UPDATE producto SET stock=stock+@cantidad,id_usuario_actualizacion=@usuario,fecha_actualizacion=now()
                WHERE id=@id AND stock<=@maximo
                """, conexion, transaccion);
            restaurar.Parameters.AddWithValue("id", linea.ProductoId);
            restaurar.Parameters.AddWithValue("cantidad", linea.Cantidad);
            restaurar.Parameters.AddWithValue("usuario", usuario);
            restaurar.Parameters.AddWithValue("maximo", int.MaxValue - linea.Cantidad);
            if (await restaurar.ExecuteNonQueryAsync(ct) == 1) continue;

            await using var consultar = new NpgsqlCommand("SELECT id FROM producto WHERE id=@id FOR UPDATE", conexion, transaccion);
            consultar.Parameters.AddWithValue("id", linea.ProductoId);
            if (await consultar.ExecuteScalarAsync(ct) is null)
                throw new InvalidOperationException($"El producto {linea.ProductoId} no existe. Se canceló la restauración completa.");
            throw new OverflowException($"La restauración del producto {linea.ProductoId} excede el stock entero máximo permitido.");
        }
        await transaccion.CommitAsync(ct);
    }

    private static async Task<Error> ExplicarRechazoAsync(
        NpgsqlConnection conexion, NpgsqlTransaction transaccion, int productoId, CancellationToken ct)
    {
        await using var consultar = new NpgsqlCommand(
            "SELECT nombre,esta_activo,stock FROM producto WHERE id=@id FOR UPDATE", conexion, transaccion);
        consultar.Parameters.AddWithValue("id", productoId);
        await using var lector = await consultar.ExecuteReaderAsync(ct);
        if (!await lector.ReadAsync(ct))
            return Error.NotFound("Stock.ProductoNoEncontrado", $"El producto {productoId} no existe.");

        var nombre = lector.GetString(0);
        return lector.GetBoolean(1)
            ? Error.Conflict("Stock.Insuficiente", $"Stock insuficiente de «{nombre}»: quedan {lector.GetInt32(2)}.")
            : Error.Conflict("Stock.ProductoInactivo", $"El producto «{nombre}» está desactivado.");
    }

    private static Result<IReadOnlyList<LineaStock>> Preparar(IReadOnlyList<LineaStock>? lineas, CancellationToken ct)
    {
        if (lineas is null || lineas.Count == 0)
            return Invalidas("Debe indicar al menos una línea de stock.");
        var cantidades = new SortedDictionary<int, int>();
        foreach (var linea in lineas)
        {
            ct.ThrowIfCancellationRequested();
            if (linea is null || linea.ProductoId <= 0 || linea.Cantidad <= 0)
                return Invalidas("Cada línea debe indicar un producto válido y una cantidad entera mayor que cero.");
            cantidades.TryGetValue(linea.ProductoId, out var anterior);
            if (linea.Cantidad > int.MaxValue - anterior)
                return Invalidas($"La cantidad acumulada del producto {linea.ProductoId} excede el entero máximo permitido.");
            cantidades[linea.ProductoId] = anterior + linea.Cantidad;
        }
        return Result.Success<IReadOnlyList<LineaStock>>(cantidades.Select(p => new LineaStock(p.Key, p.Value)).ToArray());
    }

    private static Result<IReadOnlyList<LineaStock>> Invalidas(string mensaje) =>
        Result.Failure<IReadOnlyList<LineaStock>>(Error.Validation("Stock.LineasInvalidas", mensaje));
}
