using Microsoft.Extensions.Logging;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Infrastructure.Http;

namespace PuntoMarket.Reportes.Infrastructure.Productos;

public sealed class ProductosHttpClient(
    HttpClient http, IAutorizacionActual autorizacion, ILogger<ProductosHttpClient> logger) : IProductosClient
{
    public const string MensajeNoDisponible =
        "No se pudo consultar el servicio de productos: el gráfico por categoría no está disponible.";
    private const int TamanoPagina = 100;
    private const string SinCategoria = "Sin categoría";

    public async Task<Result<IReadOnlyList<string>>> NombresDeCategoriasAsync(CancellationToken ct)
    {
        var catalogos = await ConsultarAsync<Catalogos>("api/productos/catalogos", ct);
        return catalogos?.Categorias is null
            ? Result<IReadOnlyList<string>>.Fail(MensajeNoDisponible, TipoError.NoDisponible)
            : Result<IReadOnlyList<string>>.Ok(catalogos.Categorias.Select(c => c.Nombre).ToList());
    }

    public async Task<Result<IReadOnlyDictionary<int, string>>> CategoriasDeAsync(
        IReadOnlyCollection<int> productoIds, CancellationToken ct)
    {
        var catalogos = await ConsultarAsync<Catalogos>("api/productos/catalogos", ct);
        if (catalogos?.Categorias is null) return NoDisponible();
        var nombres = catalogos.Categorias.ToDictionary(c => c.Id, c => c.Nombre);

        var pendientes = productoIds.ToHashSet();
        var categorias = new Dictionary<int, string>();
        for (var pagina = 1; pendientes.Count > 0; pagina++)
        {
            var productos = await ConsultarAsync<Pagina>(
                $"api/productos?estado=Todos&pagina={pagina}&tamanoPagina={TamanoPagina}", ct);
            if (productos?.Items is null) return NoDisponible();

            foreach (var producto in productos.Items.Where(p => pendientes.Remove(p.Id)))
                categorias[producto.Id] = nombres.GetValueOrDefault(producto.CategoriaId, SinCategoria);

            if (pagina >= productos.TotalPaginas) break;
        }

        return Result<IReadOnlyDictionary<int, string>>.Ok(categorias);
    }

    private Task<T?> ConsultarAsync<T>(string ruta, CancellationToken ct) where T : class =>
        ConsultaAutorizada.ObtenerAsync<T>(http, ruta, autorizacion, logger, ct);

    private static Result<IReadOnlyDictionary<int, string>> NoDisponible() =>
        Result<IReadOnlyDictionary<int, string>>.Fail(MensajeNoDisponible, TipoError.NoDisponible);

    private sealed record Categoria(int Id, string Nombre);

    private sealed record Catalogos(IReadOnlyList<Categoria> Categorias);

    private sealed record Producto(int Id, int CategoriaId);

    private sealed record Pagina(IReadOnlyList<Producto> Items, int TotalPaginas);
}
