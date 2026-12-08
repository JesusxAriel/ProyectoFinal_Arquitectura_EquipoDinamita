using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Compartido;
using PuntoMarket.Frontend.Reportes;

namespace PuntoMarket.Frontend.Pages.Reportes;

public sealed class ListaVentasModel(IReportesApiClient api, IClientesApiClient clientesApi) : PaginaCatalogo
{
    private const string ErrorPredeterminado = "El servicio de reportes no está disponible en este momento.";

    public static IReadOnlyList<string> Estados { get; } = ["Todos", "Pendiente", "Confirmada", "Anulada", "Cancelada"];

    public static IReadOnlyList<(string Clave, string Titulo, bool Numerica)> Columnas { get; } =
    [
        ("numero", "N.°", false), ("comprobante", "Comprobante", false), ("fecha", "Fecha y hora", false),
        ("nit", "NIT/CI", false), ("cliente", "Cliente", false), ("usuario", "Usuario", false),
        ("estado", "Estado", false), ("total", "Monto", true)
    ];

    [BindProperty(SupportsGet = true)] public string? Desde { get; set; }
    [BindProperty(SupportsGet = true)] public string? Hasta { get; set; }
    [BindProperty(SupportsGet = true)] public string? Estado { get; set; }
    [BindProperty(SupportsGet = true)] public int? ClienteId { get; set; }
    [BindProperty(SupportsGet = true)] public string? ClienteNombre { get; set; }
    [BindProperty(SupportsGet = true)] public int Pagina { get; set; } = 1;
    [BindProperty(SupportsGet = true)] public int TamanoPagina { get; set; } = 10;
    [BindProperty(SupportsGet = true)] public string OrdenarPor { get; set; } = "fecha";
    [BindProperty(SupportsGet = true)] public bool Descendente { get; set; } = true;

    public ListaVentasReporteVm? Reporte { get; private set; }
    public string? ErrorReporte { get; private set; }

    public static string EstadoVisible(string? estado) => (estado ?? string.Empty).Trim().ToUpperInvariant() switch
    {
        "PENDIENTE" => "Pendiente",
        "CONFIRMADA" => "Confirmada",
        "ANULADA" => "Anulada",
        "CANCELADA" => "Cancelada",
        _ => "Estado no reconocido"
    };

    public bool SentidoAlOrdenarPor(string columna) =>
        OrdenarPor == columna ? !Descendente : columna is "fecha" or "total" or "numero";

    public string IconoDeOrden(string columna) => OrdenarPor != columna
        ? "bi-arrow-down-up"
        : Descendente ? "bi-sort-down" : "bi-sort-up";

    public string EstadoDeOrden(string columna) => OrdenarPor != columna
        ? "none"
        : Descendente ? "descending" : "ascending";

    public IEnumerable<int> PaginasVisibles => Enumerable.Range(
        Math.Max(1, Pagina - 2),
        Math.Max(0, Math.Min(Reporte?.TotalPaginas ?? 0, Pagina + 2) - Math.Max(1, Pagina - 2) + 1));

    public Dictionary<string, string> Ruta(int pagina, string ordenarPor, bool descendente) => new()
    {
        ["Desde"] = Desde ?? "",
        ["Hasta"] = Hasta ?? "",
        ["Estado"] = Estado ?? "Todos",
        ["ClienteId"] = ClienteId?.ToString(CultureInfo.InvariantCulture) ?? "",
        ["ClienteNombre"] = ClienteNombre ?? "",
        ["TamanoPagina"] = TamanoPagina.ToString(CultureInfo.InvariantCulture),
        ["Pagina"] = pagina.ToString(CultureInfo.InvariantCulture),
        ["OrdenarPor"] = ordenarPor,
        ["Descendente"] = descendente ? "true" : "false"
    };

    public async Task OnGetAsync(CancellationToken ct)
    {
        Normalizar();
        var r = await api.ListarVentasAsync(Filtro(), Pagina, TamanoPagina, ct);
        if (r.Ok && r.Data is not null && Pagina > Math.Max(1, r.Data.TotalPaginas))
        {
            Pagina = Math.Max(1, r.Data.TotalPaginas);
            r = await api.ListarVentasAsync(Filtro(), Pagina, TamanoPagina, ct);
        }

        if (!r.Ok || r.Data is null)
        {
            ErrorReporte = MensajeApi(r) ?? ErrorPredeterminado;
            return;
        }

        Reporte = r.Data;
    }

    public Task<IActionResult> OnGetPdfAsync(CancellationToken ct) => PdfAsync(descargar: false, ct);

    public Task<IActionResult> OnGetDescargarAsync(CancellationToken ct) => PdfAsync(descargar: true, ct);

    public async Task<IActionResult> OnGetBuscarClientesAsync(string? q, CancellationToken ct)
    {
        var busqueda = (q ?? string.Empty).Trim();
        if (busqueda.Length is < 2 or > 150)
            return new JsonResult(new { ok = true, items = Array.Empty<object>() });

        var r = await clientesApi.ListarAsync(
            new ConsultaClientesVm(busqueda, "Todos", "RazonSocial", false, 1, 10), ct);
        if (!r.Ok || r.Data is null)
            return new JsonResult(new { ok = false, mensaje = r.Mensaje ?? "No se pudieron buscar los clientes." })
            { StatusCode = r.Status is >= 400 and < 600 ? r.Status : 502 };

        return new JsonResult(new
        {
            ok = true,
            items = r.Data.Items.Select(c => new { id = c.Id, nitCi = c.NitCi, razonSocial = c.RazonSocial })
        });
    }

    private async Task<IActionResult> PdfAsync(bool descargar, CancellationToken ct)
    {
        Normalizar();
        var r = await api.PdfListaVentasAsync(Filtro(), ct);
        if (r.Ok && r.Data is not null)
        {
            if (descargar) return File(r.Data.Contenido, "application/pdf", r.Data.Nombre);
            Response.Headers.ContentDisposition = $"inline; filename=\"{r.Data.Nombre}\"";
            return File(r.Data.Contenido, "application/pdf");
        }

        var mensaje = MensajeApi(r) ?? ErrorPredeterminado;
        await OnGetAsync(ct);
        ErrorReporte = mensaje;
        return Page();
    }

    private FiltroListaVentas Filtro() => new(Desde, Hasta, Estado ?? "Todos", ClienteId, OrdenarPor, Descendente);

    private void Normalizar()
    {
        // En la primera visita (sin filtros en la dirección) se muestra el mes actual de Bolivia.
        if (Desde is null && Hasta is null && PageContext.HttpContext?.Request.Query.ContainsKey("Desde") != true)
            (Desde, Hasta) = FormatoBolivia.MesActual(DateTime.UtcNow);

        Estado = Estados.Contains(Estado) ? Estado : "Todos";
        ClienteId = ClienteId > 0 ? ClienteId : null;
        ClienteNombre = ClienteId is null ? null : ClienteNombre;
        TamanoPagina = TamanoPagina is 10 or 25 or 50 or 100 ? TamanoPagina : 10;
        Pagina = Math.Clamp(Pagina, 1, int.MaxValue / 100);
        OrdenarPor = Columnas.Any(c => c.Clave == OrdenarPor) ? OrdenarPor : "fecha";
    }
}
