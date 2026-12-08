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

    [Fact]
    public async Task Cajero_no_puede_anular_y_el_handler_no_llama_a_la_api()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api, "Cajero");
        pagina.Motivo = "Motivo válido.";

        var resultado = await pagina.OnPostAnularAsync(1, default);

        Assert.IsType<PageResult>(resultado);
        Assert.Equal(StatusCodes.Status403Forbidden, pagina.Response.StatusCode);
        Assert.Equal("No tiene permiso para anular ventas.", pagina.MensajeError);
        Assert.Equal(0, api.Llamadas);
    }

    [Fact]
    public async Task Administrador_puede_anular_y_el_motivo_se_recorta_antes_de_enviarlo()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api, "Administrador");
        pagina.Motivo = "  Motivo válido.  ";

        var resultado = await pagina.OnPostAnularAsync(1, default);

        var redireccion = Assert.IsType<RedirectToPageResult>(resultado);
        Assert.Equal("/Ventas/Historial", redireccion.PageName);
        Assert.Equal("Todos", redireccion.RouteValues!["Estado"]);
        Assert.Equal(1, redireccion.RouteValues["Pagina"]);
        Assert.Equal((1, "Motivo válido."), api.SolicitudAnulacion);
        Assert.Equal("La venta V-20261207-0001 fue anulada.", pagina.Mensaje);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   \t   ")]
    public async Task Motivo_vacio_o_de_solo_espacios_es_rechazado(string motivo)
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api, "Administrador");
        pagina.Motivo = motivo;

        await pagina.OnPostAnularAsync(1, default);

        Assert.Equal("El motivo es obligatorio.", pagina.MensajeMotivoError);
        Assert.Equal(0, api.LlamadasAnular);
    }

    [Fact]
    public async Task Motivo_de_256_caracteres_es_rechazado()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api, "Administrador");
        pagina.Motivo = new string('x', 256);

        await pagina.OnPostAnularAsync(1, default);

        Assert.Equal("El motivo admite hasta 255 caracteres.", pagina.MensajeMotivoError);
        Assert.Equal(0, api.LlamadasAnular);
    }

    [Fact]
    public async Task Error_409_de_la_api_se_muestra_sin_modificar_el_mensaje()
    {
        const string mensaje = "Solo se pueden anular ventas confirmadas.";
        var api = new VentasApiEspia
        {
            EstadoErrorAnulacion = 409,
            ErrorAnulacion = mensaje
        };
        var pagina = CrearPagina(api, "Administrador");
        pagina.Motivo = "Motivo válido.";

        var resultado = await pagina.OnPostAnularAsync(1, default);

        Assert.IsType<PageResult>(resultado);
        Assert.Equal(mensaje, pagina.MensajeError);
        Assert.Equal(1, api.LlamadasAnular);
    }

    [Fact]
    public async Task Detalle_devuelve_datos_de_venta_y_sus_lineas()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api, "Administrador");

        await pagina.OnPostDetalleAsync(1, default);

        Assert.NotNull(pagina.Detalle);
        Assert.Equal("V-20261207-0001", pagina.Detalle.NroComprobante);
        Assert.Equal("JUAN PÉREZ", pagina.Detalle.RazonSocialCliente);
        Assert.Equal("Confirmada", pagina.Detalle.Estado);
        Assert.Equal("cajero1", pagina.Detalle.Usuario);
        Assert.NotEqual(default, pagina.Detalle.Fecha);
        Assert.Equal(33.00m, pagina.Detalle.Subtotal);
        Assert.Equal(0m, pagina.Detalle.Descuento);
        Assert.Equal(33.00m, pagina.Detalle.Total);
        Assert.Equal(2, pagina.Detalle.Lineas.Count);
        Assert.Equal("Arroz 1 kg", pagina.Detalle.Lineas[0].Descripcion);
        Assert.Equal(2, pagina.Detalle.Lineas[0].Cantidad);
        Assert.Equal(9.50m, pagina.Detalle.Lineas[0].PrecioUnitario);
        Assert.Equal(19.00m, pagina.Detalle.Lineas[0].Subtotal);
    }

    [Fact]
    public async Task El_detalle_es_de_solo_lectura_y_anular_abre_su_propio_modal()
    {
        var pagina = CrearPagina(new VentasApiEspia(), "Administrador");

        await pagina.OnPostDetalleAsync(1, default);

        Assert.NotNull(pagina.Detalle?.NitCiCliente);
        Assert.Null(pagina.Anulacion);

        var otra = CrearPagina(new VentasApiEspia(), "Administrador");
        await otra.OnPostPrepararAnulacionAsync(1, default);

        Assert.Equal(1, otra.Anulacion?.Id);
        Assert.Null(otra.Detalle);
    }

    [Fact]
    public async Task La_consulta_de_estado_devuelve_el_estado_actual_de_la_venta()
    {
        var pagina = CrearPagina(new VentasApiEspia());

        var resultado = Assert.IsType<JsonResult>(await pagina.OnGetEstadoVentaAsync(1, default));

        var json = System.Text.Json.JsonSerializer.Serialize(resultado.Value);
        Assert.Contains("\"ok\":true", json);
        Assert.Contains("\"estado\":", json);
        Assert.IsType<BadRequestObjectResult>(await pagina.OnGetEstadoVentaAsync(0, default));
    }

    [Fact]
    public async Task Cajero_no_puede_abrir_el_modal_de_anulacion()
    {
        var api = new VentasApiEspia();
        var pagina = CrearPagina(api, "Cajero");

        await pagina.OnPostPrepararAnulacionAsync(1, default);

        Assert.Equal(StatusCodes.Status403Forbidden, pagina.Response.StatusCode);
        Assert.Null(pagina.Anulacion);
        Assert.Equal(0, api.Llamadas);
    }

    [Fact]
    public void La_pagina_aplica_validacion_antiforgery_a_sus_solicitudes_no_seguras()
    {
        Assert.Contains(
            typeof(HistorialModel).GetCustomAttributes(inherit: true),
            atributo => atributo is AutoValidateAntiforgeryTokenAttribute);
    }

    private static HistorialModel CrearPagina(VentasApiEspia api, string rol = "Cajero")
    {
        var httpContext = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.Name, "usuario.prueba"), new Claim(ClaimTypes.Role, rol)],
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
        public int Llamadas { get; private set; }
        public int LlamadasAnular { get; private set; }
        public (int Id, string Motivo)? SolicitudAnulacion { get; private set; }
        public int? EstadoErrorAnulacion { get; init; }
        public string? ErrorAnulacion { get; init; }

        public Task<ResultadoOperacion<VentaCreadaVm>> CrearAsync(CrearVentaVm venta, CancellationToken ct)
        {
            Llamadas++;
            return _falso.CrearAsync(venta, ct);
        }

        public Task<ResultadoOperacion<PaginaVentasVm>> ListarAsync(
            int pagina, int tamanoPagina, string? estado, CancellationToken ct)
        {
            Llamadas++;
            Listados.Add((pagina, tamanoPagina, estado));
            if (FallaListado || ErrorListado is not null)
                return Task.FromResult(new ResultadoOperacion<PaginaVentasVm>(false, 503, null, ErrorListado));

            return _falso.ListarAsync(pagina, tamanoPagina, estado, ct);
        }

        public Task<ResultadoOperacion<VentaDetalleVm>> ObtenerAsync(int id, CancellationToken ct)
        {
            Llamadas++;
            return _falso.ObtenerAsync(id, ct);
        }

        public Task<ResultadoOperacion<DescuentoEstimadoVm>> DescuentoEstimadoAsync(decimal subtotal, CancellationToken ct) =>
            _falso.DescuentoEstimadoAsync(subtotal, ct);

        public Task<ResultadoOperacion<VentaAnuladaVm>> AnularAsync(int id, string motivo, CancellationToken ct)
        {
            Llamadas++;
            LlamadasAnular++;
            SolicitudAnulacion = (id, motivo);
            if (EstadoErrorAnulacion is { } estado)
                return Task.FromResult(new ResultadoOperacion<VentaAnuladaVm>(false, estado, null, ErrorAnulacion));

            return _falso.AnularAsync(id, motivo, ct);
        }
    }

    private sealed class TempDataProviderDePrueba : ITempDataProvider
    {
        public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();

        public void SaveTempData(HttpContext context, IDictionary<string, object> values)
        {
        }
    }
}
