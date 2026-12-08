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

    public async Task<Result> DescontarAsync(IReadOnlyList<LineaStock> lineas, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var preparadas = Preparar(lineas, ct);
        if (preparadas.IsFailure) return Result.Failure(preparadas.Error);

        await using var conexion = await source.OpenConnectionAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        foreach (var linea in preparadas.Value)
        {
            await using var descontar = new NpgsqlCommand("""
                UPDATE producto SET stock=stock-@cantidad,fecha_actualizacion=now()
                WHERE id=@id AND esta_activo AND stock>=@cantidad
                """, conexion, transaccion);
            descontar.Parameters.AddWithValue("id", linea.ProductoId);
            descontar.Parameters.AddWithValue("cantidad", linea.Cantidad);
            if (await descontar.ExecuteNonQueryAsync(ct) == 1) continue;

            await using var consultar = new NpgsqlCommand("SELECT esta_activo FROM producto WHERE id=@id FOR UPDATE", conexion, transaccion);
            consultar.Parameters.AddWithValue("id", linea.ProductoId);
            var activo = await consultar.ExecuteScalarAsync(ct);
            var error = activo is null
                ? Error.NotFound("Stock.ProductoNoEncontrado", $"El producto {linea.ProductoId} no existe.")
                : !(bool)activo
                    ? Error.Conflict("Stock.ProductoInactivo", $"El producto {linea.ProductoId} está desactivado.")
                    : Error.Conflict("Stock.Insuficiente", $"Stock insuficiente del producto {linea.ProductoId}.");
            // DisposeAsync revierte toda la transacción antes de devolver el fallo.
            return Result.Failure(error);
        }
        await transaccion.CommitAsync(ct);
        return Result.Success();
    }

    /// <remarks>
    /// El puerto no devuelve Result: argumentos inválidos producen ArgumentException,
    /// un producto ausente InvalidOperationException y un stock fuera de rango OverflowException.
    /// Todos los fallos revierten la operación completa; infraestructura y cancelación se propagan.
    /// </remarks>
    public async Task RestaurarAsync(IReadOnlyList<LineaStock> lineas, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var preparadas = Preparar(lineas, ct);
        if (preparadas.IsFailure) throw new ArgumentException(preparadas.Error.Message, nameof(lineas));

        await using var conexion = await source.OpenConnectionAsync(ct);
        await using var transaccion = await conexion.BeginTransactionAsync(ct);
        foreach (var linea in preparadas.Value)
        {
            await using var restaurar = new NpgsqlCommand("""
                UPDATE producto SET stock=stock+@cantidad,fecha_actualizacion=now()
                WHERE id=@id AND stock<=@maximo
                """, conexion, transaccion);
            restaurar.Parameters.AddWithValue("id", linea.ProductoId);
            restaurar.Parameters.AddWithValue("cantidad", linea.Cantidad);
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
