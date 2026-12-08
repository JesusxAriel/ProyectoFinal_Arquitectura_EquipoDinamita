using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using PuntoMarket.Frontend.Catalogos;
using PuntoMarket.Frontend.Pages.Ventas;
using PuntoMarket.Frontend.Ventas;

namespace PuntoMarket.Frontend.Tests.Ventas;

public sealed class HistorialPageTests
{
    [Fact]
    public async Task Listado_por_defecto_consulta_todos_los_estados()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api);

        await pagina.OnGetAsync(default);

        Assert.Equal("Todos", pagina.Estado);
        Assert.Null(Assert.Single(api.Listados).Estado);
        Assert.Equal(12, pagina.Resultado!.Total);
    }

    [Theory]
    [InlineData("Pendiente")]
    [InlineData("Confirmada")]
    [InlineData("Anulada")]
    [InlineData("Cancelada")]
    public async Task Listado_filtra_por_cada_estado(string estado)
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api);
        pagina.Estado = estado;

        await pagina.OnGetAsync(default);

        Assert.Equal(estado, Assert.Single(api.Listados).Estado);
        Assert.Equal(3, pagina.Resultado!.Total);
        Assert.All(pagina.Resultado.Items, venta => Assert.Equal(estado, venta.Estado));
    }

    [Fact]
    public async Task Estado_invalido_se_trata_como_todos()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api);
        pagina.Estado = "Otro";

        await pagina.OnGetAsync(default);

        Assert.Equal("Todos", pagina.Estado);
        Assert.Null(Assert.Single(api.Listados).Estado);
        Assert.Equal(12, pagina.Resultado!.Total);
    }

    [Fact]
    public async Task Listado_pagina_de_diez_conserva_el_estado_y_devuelve_dos_en_la_segunda()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api);

        await pagina.OnGetAsync(default);
        api.Listados.Clear();
        pagina.Pagina = 2;
        pagina.Estado = "Todos";
        await pagina.OnGetAsync(default);

        Assert.Equal((2, 10, null), Assert.Single(api.Listados));
        Assert.Equal(2, pagina.Resultado!.Items.Count);
    }

    [Fact]
    public async Task Pagina_menor_que_uno_se_ajusta_a_uno()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api);
        pagina.Pagina = 0;

        await pagina.OnGetAsync(default);

        Assert.Equal(1, pagina.Pagina);
        Assert.Equal(1, Assert.Single(api.Listados).Pagina);
    }

    [Fact]
    public async Task Pagina_mayor_que_el_total_se_ajusta_y_vuelve_a_consultar()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api);
        pagina.Pagina = 8;

        await pagina.OnGetAsync(default);

        Assert.Equal(2, pagina.Pagina);
        Assert.Equal([8, 2], api.Listados.Select(solicitud => solicitud.Pagina));
        Assert.Equal(2, pagina.Resultado!.Items.Count);
    }

    [Fact]
    public async Task Error_de_api_se_muestra_sin_romper_la_pagina()
    {
        var api = new VentasApiEspia
        {
            ErrorListado = "El Gateway no está disponible."
        };
        var pagina = CrearPagina(api);

        await pagina.OnGetAsync(default);

        Assert.Null(pagina.Resultado);
        Assert.Equal("El Gateway no está disponible.", pagina.MensajeError);
    }

    [Fact]
    public async Task Error_sin_mensaje_de_api_usa_el_mensaje_formal_predeterminado()
    {
        var api = new VentasApiEspia { FallaListado = true };
        var pagina = CrearPagina(api);

        await pagina.OnGetAsync(default);

        Assert.Equal("No se pudo cargar el historial de ventas. Inténtelo de nuevo.", pagina.MensajeError);
    }

    [Fact]
    public async Task Obtener_detalle_conserva_el_filtro_y_la_pagina()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api);
        pagina.Estado = "Confirmada";
        pagina.Pagina = 1;

        var resultado = await pagina.OnPostDetalleAsync(1, default);

        Assert.IsType<PageResult>(resultado);
        Assert.NotNull(pagina.Detalle);
        Assert.Equal("Confirmada", pagina.Estado);
        Assert.Equal("Confirmada", api.Listados.Last().Estado);
    }

    private static HistorialModel CrearPagina(VentasApiEspia api)
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "cajero1"), new Claim(ClaimTypes.Role, "Cajero")],
                "Pruebas"))
        };
        var actionContext = new ActionContext(httpContext, new RouteData(), new PageActionDescriptor());
        var pagina = new HistorialModel(api)
        {
            PageContext = new PageContext(actionContext),
            TempData = new TempDataDictionary(httpContext, new TempDataProviderDePrueba())
        };
        return pagina;
    }

    private sealed class VentasApiEspia : IVentasApiClient
    {
        private readonly VentasApiClientFalso _falso = new();

        public List<(int Pagina, int Tamano, string? Estado)> Listados { get; } = [];
        public string? ErrorListado { get; init; }
        public bool FallaListado { get; init; }

        public Task<ResultadoOperacion<VentaCreadaVm>> CrearAsync(CrearVentaVm venta, CancellationToken ct) =>
            _falso.CrearAsync(venta, ct);

        public Task<ResultadoOperacion<PaginaVentasVm>> ListarAsync(
            int pagina, int tamanoPagina, string? estado, CancellationToken ct)
        {
            Listados.Add((pagina, tamanoPagina, estado));
            if (FallaListado || ErrorListado is not null)
                return Task.FromResult(new ResultadoOperacion<PaginaVentasVm>(false, 503, null, ErrorListado));

            return _falso.ListarAsync(pagina, tamanoPagina, estado, ct);
        }

        public Task<ResultadoOperacion<VentaDetalleVm>> ObtenerAsync(int id, CancellationToken ct) =>
            _falso.ObtenerAsync(id, ct);

        public Task<ResultadoOperacion<VentaAnuladaVm>> AnularAsync(int id, string motivo, CancellationToken ct) =>
            _falso.AnularAsync(id, motivo, ct);
    }

    private sealed class TempDataProviderDePrueba : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values)
        {
        }
    }
}
