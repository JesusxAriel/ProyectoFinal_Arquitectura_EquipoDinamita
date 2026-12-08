using System.Globalization;
using PuntoMarket.Reportes.Application.Filtros;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Application.Ports.Consultas;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Domain.Resumen;

namespace PuntoMarket.Reportes.Application.VentasPorCategoria;

public sealed record ConsultaVentasPorCategoria(
    string? Desde = null, string? Hasta = null, string? Categoria = null, string? Primeras = null);

public sealed record FilaCategoria(string Categoria, long Unidades, decimal Monto, decimal Porcentaje);

public sealed record PuntoSemanal(DateOnly Semana, decimal Monto);

public sealed record ProductoVendido(string Producto, string Categoria, long Unidades, decimal Monto);

public sealed record VentasPorCategoriaDto(
    DateOnly? Desde,
    DateOnly? Hasta,
    string Categoria,
    int? Primeras,
    decimal MontoTotal,
    long Unidades,
    IReadOnlyList<FilaCategoria> Categorias,
    IReadOnlyList<PuntoSemanal> Semanas,
    IReadOnlyList<ProductoVendido> TopProductos,
    IReadOnlyList<string> CategoriasDisponibles)
{
    public string? CategoriaLider => Categorias.Count > 0 ? Categorias[0].Categoria : null;
}

public interface IVentasPorCategoriaService
{
    Task<Result<VentasPorCategoriaDto>> ObtenerAsync(ConsultaVentasPorCategoria consulta, CancellationToken ct);
}

public sealed class VentasPorCategoriaService(IConsultaLineasVendidas ventas, IProductosClient catalogo)
    : IVentasPorCategoriaService
{
    public const string Todas = "Todas";
    public const int PrimerasMaximo = 100;
    public const int ProductosEnElTop = 5;
    public const string MensajePrimeras = "«Primeras N categorías» debe ser un número entero entre 1 y 100.";
    public const string MensajeProductosNoDisponible =
        "No se pudo consultar el servicio de productos. Intente de nuevo en unos segundos.";
    private const string SinCategoria = "Sin categoría";

    private static readonly StringComparer PorNombre = StringComparer.Create(CultureInfo.GetCultureInfo("es-BO"), ignoreCase: true);

    public async Task<Result<VentasPorCategoriaDto>> ObtenerAsync(ConsultaVentasPorCategoria consulta, CancellationToken ct)
    {
        var periodo = Periodo.Crear(consulta.Desde, consulta.Hasta);
        if (periodo.IsFail) return Result<VentasPorCategoriaDto>.Fail(periodo.Error);
        if (!LeerPrimeras(consulta.Primeras, out var primeras))
            return Result<VentasPorCategoriaDto>.Fail(MensajePrimeras);

        var nombres = await catalogo.NombresDeCategoriasAsync(ct);
        if (nombres.IsFail) return NoDisponible();
        var disponibles = nombres.Value.Distinct(PorNombre).OrderBy(n => n, PorNombre).ToList();

        var lineas = await ventas.ConsultarAsync(periodo.Value.InicioUtc, periodo.Value.FinUtcExclusivo, ct);
        IReadOnlyDictionary<int, string> categoriaDe = new Dictionary<int, string>();
        if (lineas.Count > 0)
        {
            var consultadas = await catalogo.CategoriasDeAsync(lineas.Select(l => l.ProductoId).Distinct().ToList(), ct);
            if (consultadas.IsFail) return NoDisponible();
            categoriaDe = consultadas.Value;
        }

        string Categoria(LineaVendida linea) => categoriaDe.GetValueOrDefault(linea.ProductoId, SinCategoria);

        var pedida = string.IsNullOrWhiteSpace(consulta.Categoria) || PorNombre.Equals(consulta.Categoria.Trim(), Todas)
            ? null
            : consulta.Categoria.Trim();
        var filtradas = pedida is null ? lineas : lineas.Where(l => PorNombre.Equals(Categoria(l), pedida)).ToList();

        var grupos = filtradas
            .GroupBy(Categoria)
            .Select(g => (Nombre: g.Key, Unidades: g.Sum(l => (long)l.Cantidad), Monto: g.Sum(l => l.Subtotal)))
            .OrderByDescending(g => g.Monto)
            .ThenBy(g => g.Nombre, PorNombre)
            .Take(primeras ?? int.MaxValue)
            .ToList();
        var incluidas = grupos.Select(g => g.Nombre).ToHashSet();
        var visibles = filtradas.Where(l => incluidas.Contains(Categoria(l))).ToList();
        var total = grupos.Sum(g => g.Monto);

        return Result<VentasPorCategoriaDto>.Ok(new VentasPorCategoriaDto(
            periodo.Value.Desde,
            periodo.Value.Hasta,
            pedida ?? Todas,
            primeras,
            total,
            grupos.Sum(g => g.Unidades),
            grupos.Select(g => new FilaCategoria(g.Nombre, g.Unidades, g.Monto,
                total == 0 ? 0 : Math.Round(g.Monto * 100 / total, 1))).ToList(),
            visibles
                .GroupBy(l => LunesDe(l.Fecha))
                .Select(g => new PuntoSemanal(g.Key, g.Sum(l => l.Subtotal)))
                .OrderBy(p => p.Semana)
                .ToList(),
            visibles
                .GroupBy(l => l.ProductoId)
                .Select(g => new ProductoVendido(g.First().Descripcion, Categoria(g.First()),
                    g.Sum(l => (long)l.Cantidad), g.Sum(l => l.Subtotal)))
                .OrderByDescending(p => p.Unidades)
                .ThenByDescending(p => p.Monto)
                .ThenBy(p => p.Producto, PorNombre)
                .Take(ProductosEnElTop)
                .ToList(),
            disponibles));
    }

    private static DateOnly LunesDe(DateTime fechaUtc)
    {
        var dia = DateOnly.FromDateTime(HoraBolivia.DesdeUtc(fechaUtc));
        return dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));
    }

    private static bool LeerPrimeras(string? texto, out int? primeras)
    {
        primeras = null;
        if (string.IsNullOrWhiteSpace(texto)) return true;
        if (!int.TryParse(texto.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var numero)
            || numero is < 1 or > PrimerasMaximo)
            return false;
        primeras = numero;
        return true;
    }

    private static Result<VentasPorCategoriaDto> NoDisponible() =>
        Result<VentasPorCategoriaDto>.Fail(MensajeProductosNoDisponible, TipoError.NoDisponible);
}
