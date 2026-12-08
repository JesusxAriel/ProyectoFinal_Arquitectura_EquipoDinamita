using System.Globalization;
using PuntoMarket.Reportes.Application.Filtros;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;

namespace PuntoMarket.Reportes.Application.ListaVentas;

public sealed record VentaListadoDto(
    int Id,
    string NroComprobante,
    DateTime Fecha,
    int IdCliente,
    string RazonSocialCliente,
    decimal Total,
    string Estado,
    string Usuario,
    string? NitCiCliente = null);

public sealed record PaginaResultado<T>(
    IReadOnlyList<T> Items, int Pagina, int TamanoPagina, long Total, int TotalPaginas, string? Aviso = null,
    TotalesVentas? Totales = null);

public sealed record ConsultaListaVentas(
    int Pagina, int TamanoPagina, string OrdenarPor = "fecha", bool Descendente = true,
    string? Desde = null, string? Hasta = null, string? Estado = null, int? ClienteId = null);

public sealed record TotalesVentas(int Confirmadas, decimal MontoTotal, decimal Promedio, decimal VentaMasAlta, int Anuladas)
{
    public static TotalesVentas De(IReadOnlyCollection<VentaListadoDto> ventas)
    {
        var confirmadas = ventas.Where(v => Es(v, "Confirmada")).Select(v => v.Total).ToList();
        return new TotalesVentas(
            confirmadas.Count,
            confirmadas.Sum(),
            confirmadas.Count == 0 ? 0 : Math.Round(confirmadas.Average(), 2),
            confirmadas.Count == 0 ? 0 : confirmadas.Max(),
            ventas.Count(v => Es(v, "Anulada")));
    }

    private static bool Es(VentaListadoDto venta, string estado) =>
        string.Equals(venta.Estado, estado, StringComparison.OrdinalIgnoreCase);
}

public sealed record ReporteListaVentas(
    IReadOnlyList<VentaListadoDto> Ventas,
    TotalesVentas Totales,
    Periodo Periodo,
    string Estado,
    string Cliente,
    string OrdenarPor,
    bool Descendente,
    bool Limitado,
    string? Aviso);

public interface IListaVentasService
{
    Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(ConsultaListaVentas consulta, CancellationToken ct);

    Task<Result<ReporteListaVentas>> ReporteAsync(ConsultaListaVentas consulta, CancellationToken ct);
}

public sealed class ListaVentasService(IVentasClient ventas, IClientesClient clientes) : IListaVentasService
{
    public const int TamanoPaginaMaximo = 100;
    public const int LimiteDeVentas = 1000;
    public const string MensajeLimite = "Se incluyen solo las 1000 ventas más recientes que cumplen los filtros.";
    public const string MensajeVentasNoDisponible = "El servicio de ventas no está disponible. Intente de nuevo en unos segundos.";

    private static readonly StringComparer PorNombre = StringComparer.Create(CultureInfo.GetCultureInfo("es-BO"), ignoreCase: true);
    private static readonly string[] Estados = ["Todos", "Pendiente", "Confirmada", "Anulada", "Cancelada"];
    private static readonly string[] Columnas = ["numero", "comprobante", "fecha", "nit", "cliente", "usuario", "estado", "total"];

    public async Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(ConsultaListaVentas consulta, CancellationToken ct)
    {
        if (consulta.Pagina < 1)
            return Result<PaginaResultado<VentaListadoDto>>.Fail("La página debe ser mayor o igual a 1.");
        if (consulta.TamanoPagina < 1 || consulta.TamanoPagina > TamanoPaginaMaximo)
            return Result<PaginaResultado<VentaListadoDto>>.Fail($"El tamaño de página debe estar entre 1 y {TamanoPaginaMaximo}.");

        var reporte = await ReporteAsync(consulta, ct);
        if (reporte.IsFail) return Result<PaginaResultado<VentaListadoDto>>.Fail(reporte.Error, reporte.Tipo);

        var filtradas = reporte.Value.Ventas;
        var pagina = filtradas
            .Skip((int)Math.Min((consulta.Pagina - 1L) * consulta.TamanoPagina, int.MaxValue))
            .Take(consulta.TamanoPagina)
            .ToList();
        var totalPaginas = (int)Math.Ceiling(filtradas.Count / (double)consulta.TamanoPagina);
        var aviso = reporte.Value.Limitado
            ? string.Join(' ', new[] { reporte.Value.Aviso, MensajeLimite }.Where(a => a is not null))
            : reporte.Value.Aviso;

        return Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            pagina, consulta.Pagina, consulta.TamanoPagina, filtradas.Count, totalPaginas, aviso, reporte.Value.Totales));
    }

    public async Task<Result<ReporteListaVentas>> ReporteAsync(ConsultaListaVentas consulta, CancellationToken ct)
    {
        var periodo = Periodo.Crear(consulta.Desde, consulta.Hasta);
        if (periodo.IsFail) return Result<ReporteListaVentas>.Fail(periodo.Error);
        var columna = consulta.OrdenarPor.ToLowerInvariant();
        if (!Columnas.Contains(columna))
            return Result<ReporteListaVentas>.Fail("No se puede ordenar por la columna pedida.");

        var pedido = string.IsNullOrWhiteSpace(consulta.Estado) ? "Todos" : consulta.Estado.Trim();
        var estado = Estados.FirstOrDefault(e => string.Equals(e, pedido, StringComparison.OrdinalIgnoreCase));
        if (estado is null) return Result<ReporteListaVentas>.Fail("El estado elegido no es válido.");
        if (consulta.ClienteId is <= 0) return Result<ReporteListaVentas>.Fail("El cliente elegido no es válido.");

        var todas = await ObtenerTodasAsync(ct);
        if (todas.IsFail) return Result<ReporteListaVentas>.Fail(todas.Error, todas.Tipo);

        var filtradas = todas.Value
            .Where(v => periodo.Value.Incluye(v.Fecha))
            .Where(v => estado == "Todos" || string.Equals(v.Estado, estado, StringComparison.OrdinalIgnoreCase))
            .Where(v => consulta.ClienteId is null || v.IdCliente == consulta.ClienteId)
            .OrderByDescending(v => v.Fecha)
            .ThenByDescending(v => v.Id)
            .ToList();
        var limitado = filtradas.Count > LimiteDeVentas;

        var (completadas, aviso) = await CompletarClientesAsync(filtradas.Take(LimiteDeVentas).ToList(), ct);
        var ordenadas = Ordenar(completadas, consulta).ToList();

        return Result<ReporteListaVentas>.Ok(new ReporteListaVentas(
            ordenadas,
            TotalesVentas.De(ordenadas),
            periodo.Value,
            estado,
            await NombreDelClienteAsync(consulta.ClienteId, ordenadas, ct),
            columna,
            consulta.Descendente,
            limitado,
            aviso));
    }

    private async Task<string> NombreDelClienteAsync(int? clienteId, IReadOnlyList<VentaListadoDto> lista, CancellationToken ct)
    {
        if (clienteId is not { } id) return "Todos";
        if (lista.Count > 0) return lista[0].RazonSocialCliente;

        var actuales = await clientes.ObtenerAsync([id], ct);
        return actuales.IsOk && actuales.Value.TryGetValue(id, out var cliente) ? cliente.RazonSocial : $"N.° {id}";
    }

    private async Task<Result<IReadOnlyList<VentaListadoDto>>> ObtenerTodasAsync(CancellationToken ct)
    {
        var todas = new List<VentaListadoDto>();
        var totalPaginas = 1;
        for (var pagina = 1; pagina <= totalPaginas; pagina++)
        {
            var recibida = await ventas.ListarAsync(pagina, TamanoPaginaMaximo, ct);
            if (recibida.IsFail) return Result<IReadOnlyList<VentaListadoDto>>.Fail(recibida.Error, recibida.Tipo);

            todas.AddRange(recibida.Value.Items);
            totalPaginas = recibida.Value.TotalPaginas;
        }

        return Result<IReadOnlyList<VentaListadoDto>>.Ok(todas.DistinctBy(v => v.Id).ToList());
    }

    private async Task<(IReadOnlyList<VentaListadoDto> Ventas, string? Aviso)> CompletarClientesAsync(
        IReadOnlyList<VentaListadoDto> lista, CancellationToken ct)
    {
        if (lista.Count == 0) return (lista, null);

        var actuales = await clientes.ObtenerAsync(lista.Select(v => v.IdCliente).Distinct().ToList(), ct);
        if (actuales.IsFail) return (lista, actuales.Error);

        return (lista.Select(venta => actuales.Value.TryGetValue(venta.IdCliente, out var cliente)
            ? venta with { RazonSocialCliente = cliente.RazonSocial, NitCiCliente = cliente.NitCi }
            : venta).ToList(), null);
    }

    private static IOrderedEnumerable<VentaListadoDto> Ordenar(
        IReadOnlyList<VentaListadoDto> lista, ConsultaListaVentas consulta)
    {
        var desc = consulta.Descendente;
        var ordenada = consulta.OrdenarPor.ToLowerInvariant() switch
        {
            "numero" => Ordenar(lista, v => v.Id, Comparer<int>.Default, desc),
            "comprobante" => Ordenar(lista, v => v.NroComprobante, StringComparer.Ordinal, desc),
            "nit" => Ordenar(lista, v => v.NitCiCliente ?? "", StringComparer.Ordinal, desc),
            "cliente" => Ordenar(lista, v => v.RazonSocialCliente, PorNombre, desc),
            "usuario" => Ordenar(lista, v => v.Usuario, PorNombre, desc),
            "estado" => Ordenar(lista, v => v.Estado, PorNombre, desc),
            "total" => Ordenar(lista, v => v.Total, Comparer<decimal>.Default, desc),
            _ => Ordenar(lista, v => v.Fecha, Comparer<DateTime>.Default, desc)
        };
        return ordenada.ThenByDescending(v => v.Id);
    }

    private static IOrderedEnumerable<VentaListadoDto> Ordenar<TClave>(
        IReadOnlyList<VentaListadoDto> lista, Func<VentaListadoDto, TClave> clave, IComparer<TClave> comparador, bool descendente) =>
        descendente ? lista.OrderByDescending(clave, comparador) : lista.OrderBy(clave, comparador);
}
