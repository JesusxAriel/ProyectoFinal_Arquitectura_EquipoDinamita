using System.Globalization;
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
    IReadOnlyList<T> Items, int Pagina, int TamanoPagina, long Total, int TotalPaginas, string? Aviso = null);

public sealed record ConsultaListaVentas(int Pagina, int TamanoPagina, string OrdenarPor = "fecha", bool Descendente = true);

public interface IListaVentasService
{
    Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(ConsultaListaVentas consulta, CancellationToken ct);
}

public sealed class ListaVentasService(IVentasClient ventas, IClientesClient clientes) : IListaVentasService
{
    public const int TamanoPaginaMaximo = 100;
    public const string MensajeVentasNoDisponible = "El servicio de ventas no está disponible. Intente de nuevo en unos segundos.";

    private static readonly StringComparer PorNombre = StringComparer.Create(CultureInfo.GetCultureInfo("es-BO"), ignoreCase: true);

    public async Task<Result<PaginaResultado<VentaListadoDto>>> ListarAsync(ConsultaListaVentas consulta, CancellationToken ct)
    {
        var error = Validar(consulta);
        if (error is not null) return Result<PaginaResultado<VentaListadoDto>>.Fail(error);

        var todas = await ObtenerTodasAsync(ct);
        if (todas.IsFail) return Result<PaginaResultado<VentaListadoDto>>.Fail(todas.Error, todas.Tipo);

        var (completadas, aviso) = await CompletarClientesAsync(todas.Value, ct);
        var pagina = Ordenar(completadas, consulta)
            .Skip((int)Math.Min((consulta.Pagina - 1L) * consulta.TamanoPagina, int.MaxValue))
            .Take(consulta.TamanoPagina)
            .ToList();
        var totalPaginas = (int)Math.Ceiling(completadas.Count / (double)consulta.TamanoPagina);

        return Result<PaginaResultado<VentaListadoDto>>.Ok(new PaginaResultado<VentaListadoDto>(
            pagina, consulta.Pagina, consulta.TamanoPagina, completadas.Count, totalPaginas, aviso));
    }

    private static string? Validar(ConsultaListaVentas consulta)
    {
        if (consulta.Pagina < 1) return "La página debe ser mayor o igual a 1.";
        if (consulta.TamanoPagina < 1 || consulta.TamanoPagina > TamanoPaginaMaximo)
            return $"El tamaño de página debe estar entre 1 y {TamanoPaginaMaximo}.";
        return consulta.OrdenarPor.ToLowerInvariant() is "fecha" or "total" or "cliente"
            ? null
            : "Solo se puede ordenar por fecha, total o cliente.";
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
        var ordenada = consulta.OrdenarPor.ToLowerInvariant() switch
        {
            "total" => Ordenar(lista, v => v.Total, Comparer<decimal>.Default, consulta.Descendente),
            "cliente" => Ordenar(lista, v => v.RazonSocialCliente, PorNombre, consulta.Descendente),
            _ => Ordenar(lista, v => v.Fecha, Comparer<DateTime>.Default, consulta.Descendente)
        };
        return ordenada.ThenByDescending(v => v.Id);
    }

    private static IOrderedEnumerable<VentaListadoDto> Ordenar<TClave>(
        IReadOnlyList<VentaListadoDto> lista, Func<VentaListadoDto, TClave> clave, IComparer<TClave> comparador, bool descendente) =>
        descendente ? lista.OrderByDescending(clave, comparador) : lista.OrderBy(clave, comparador);
}
