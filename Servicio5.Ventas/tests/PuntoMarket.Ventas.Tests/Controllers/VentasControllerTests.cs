using System.Security.Claims;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PuntoMarket.Ventas.Api.Controllers;
using PuntoMarket.Ventas.Api.Security;
using PuntoMarket.Ventas.Application.Dtos;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Domain;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Controllers;

public sealed class VentasControllerTests
{
    private const string CrearJson = """
        {"idCliente":4,"lineas":[{"productoId":3,"descripcion":"Café ñ","cantidad":2,"precioUnitario":9.50}],"usuario":"usuario-falsificado"}
        """;

    [Fact]
    public async Task Crear_delega_el_comando_oficial_y_el_usuario_autenticado_y_devuelve_202()
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("POST", "/api/ventas", CrearJson, "Cajero");

        Assert.Equal(202, respuesta.Estado);
        Assert.Equal(new[] { "ventaId", "nroComprobante", "estado" }, respuesta.Json.EnumerateObject().Select(p => p.Name));
        Assert.Equal(12, respuesta.Json.GetProperty("ventaId").GetInt32());
        Assert.Equal("V-PRUEBA-0012", respuesta.Json.GetProperty("nroComprobante").GetString());
        Assert.Equal("Pendiente", respuesta.Json.GetProperty("estado").GetString());
        Assert.Equal(4, api.Casos.Comando!.IdCliente);
        Assert.Equal(new LineaVentaCommand(3, "Café ñ", 2, 9.50m), Assert.Single(api.Casos.Comando.Lineas));
        Assert.Equal("caja.autenticada", api.Casos.UsuarioCreacion);
        Assert.Equal(1, api.Casos.Creaciones);
    }

    [Fact]
    public async Task Listar_usa_los_valores_predeterminados_del_query_oficial_y_la_estructura_paginada()
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("GET", "/api/ventas");

        Assert.Equal(200, respuesta.Estado);
        Assert.Equal(new ListarVentasQuery(), api.Casos.Consulta);
        Assert.Equal(new[] { "items", "pagina", "tamanoPagina", "total", "totalPaginas" }, respuesta.Json.EnumerateObject().Select(p => p.Name));
        Assert.Equal(1, respuesta.Json.GetProperty("pagina").GetInt32());
        Assert.Equal(10, respuesta.Json.GetProperty("tamanoPagina").GetInt32());
        Assert.Equal(2, respuesta.Json.GetProperty("items").GetArrayLength());
    }

    [Theory]
    [InlineData("Pendiente")]
    [InlineData("Confirmada")]
    [InlineData("Anulada")]
    [InlineData("Cancelada")]
    [InlineData("")]
    public async Task Listar_delega_paginacion_y_filtro_sin_imponer_limites_no_contractuales(string estado)
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("GET", $"/api/ventas?pagina=2&tamanoPagina=1001&estado={estado}");

        Assert.Equal(200, respuesta.Estado);
        Assert.Equal(new ListarVentasQuery(2, 1001, estado.Length == 0 ? null : estado), api.Casos.Consulta);
    }

    [Fact]
    public async Task No_reordena_la_pagina_devuelta_por_el_caso_de_uso()
    {
        await using var api = new ApiDePrueba();
        var anterior = api.Casos.Pagina.Items[1];
        var reciente = api.Casos.Pagina.Items[0];
        api.Casos.Pagina = new PaginaResultado<VentaResumenDto>([anterior, reciente], 1, 10, 2, 1);

        var respuesta = await api.EnviarAsync("GET", "/api/ventas");

        Assert.Equal(new[] { anterior.Id, reciente.Id }, respuesta.Json.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetInt32()));
    }

    [Fact]
    public async Task Obtener_delega_el_identificador_y_devuelve_el_detalle_oficial()
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("GET", "/api/ventas/12");

        Assert.Equal(200, respuesta.Estado);
        Assert.Equal(12, api.Casos.IdConsultado);
        Assert.Equal(12, respuesta.Json.GetProperty("id").GetInt32());
        Assert.Equal("V-PRUEBA-0012", respuesta.Json.GetProperty("nroComprobante").GetString());
        Assert.Equal(19m, respuesta.Json.GetProperty("subtotal").GetDecimal());
        Assert.Equal(0m, respuesta.Json.GetProperty("descuento").GetDecimal());
        Assert.True(respuesta.Json.TryGetProperty("motivoAnulacion", out _));
        Assert.Equal(3, respuesta.Json.GetProperty("lineas")[0].GetProperty("productoId").GetInt32());
    }

    [Fact]
    public async Task Anular_delega_motivo_y_usuario_del_token_y_devuelve_la_respuesta_contractual()
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("POST", "/api/ventas/12/anular",
            """{"motivo":" Error de digitación ñ ","usuario":"usuario-falsificado"}""");

        Assert.Equal(202, respuesta.Estado);
        Assert.Equal(new[] { "ventaId", "estado" }, respuesta.Json.EnumerateObject().Select(p => p.Name));
        Assert.Equal(12, respuesta.Json.GetProperty("ventaId").GetInt32());
        Assert.Equal("Anulada", respuesta.Json.GetProperty("estado").GetString());
        Assert.Equal(12, api.Casos.IdAnulado);
        Assert.Equal(" Error de digitación ñ ", api.Casos.Motivo);
        Assert.Equal("caja.autenticada", api.Casos.UsuarioAnulacion);
        Assert.Equal(1, api.Casos.Anulaciones);
    }

    [Theory]
    [InlineData("?pagina=0")]
    [InlineData("?pagina=-1")]
    [InlineData("?tamanoPagina=0")]
    [InlineData("?tamanoPagina=-1")]
    [InlineData("?estado=DESCONOCIDO")]
    [InlineData("?estado=pendiente")]
    [InlineData("?pagina=no-numero")]
    public async Task Parametros_invalidos_producen_400_ProblemDetails_sin_invocar_el_caso(string query)
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("GET", "/api/ventas" + query);

        VerificarProblema(respuesta, 400);
        Assert.Equal(0, api.Casos.TotalLlamadas);
    }

    public static IEnumerable<object?[]> CreacionesInvalidas()
    {
        yield return [null];
        yield return ["no JSON"];
        yield return ["{}"];
        yield return ["""{"idCliente":0,"lineas":[]}"""];
        yield return ["""{"idCliente":4,"lineas":null}"""];
        yield return ["""{"idCliente":4,"lineas":[]}"""];
        yield return ["""{"idCliente":4,"lineas":[null]}"""];
        foreach (var linea in new object[]
        {
            new { ProductoId = 0, Descripcion = "Producto", Cantidad = 1, PrecioUnitario = 1m },
            new { ProductoId = 3, Descripcion = " ", Cantidad = 1, PrecioUnitario = 1m },
            new { ProductoId = 3, Descripcion = "Producto", Cantidad = 0, PrecioUnitario = 1m },
            new { ProductoId = 3, Descripcion = "Producto", Cantidad = 1, PrecioUnitario = -1m }
        })
            yield return [JsonSerializer.Serialize(new { IdCliente = 4, Lineas = new[] { linea } }, new JsonSerializerOptions(JsonSerializerDefaults.Web))];
    }

    [Theory]
    [MemberData(nameof(CreacionesInvalidas))]
    public async Task Creacion_invalida_produce_400_sin_efectos(string? cuerpo)
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("POST", "/api/ventas", cuerpo);

        VerificarProblema(respuesta, 400);
        Assert.Equal(0, api.Casos.TotalLlamadas);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("{}")]
    [InlineData("""{"motivo":null}""")]
    [InlineData("""{"motivo":""}""")]
    [InlineData("""{"motivo":"   "}""")]
    public async Task Anulacion_sin_motivo_produce_400_sin_efectos(string? cuerpo)
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("POST", "/api/ventas/12/anular", cuerpo);

        VerificarProblema(respuesta, 400);
        Assert.Equal(0, api.Casos.TotalLlamadas);
    }

    [Theory]
    [InlineData("GET", "/api/ventas/0")]
    [InlineData("GET", "/api/ventas/-1")]
    [InlineData("POST", "/api/ventas/0/anular")]
    [InlineData("POST", "/api/ventas/-1/anular")]
    public async Task Identificadores_no_positivos_producen_400(string metodo, string ruta)
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync(metodo, ruta, """{"motivo":"Error"}""");

        VerificarProblema(respuesta, 400);
        Assert.Equal(0, api.Casos.TotalLlamadas);
    }

    public static IEnumerable<object?[]> Permisos()
    {
        foreach (var (metodo, ruta) in new[]
        {
            ("POST", "/api/ventas"), ("GET", "/api/ventas"),
            ("GET", "/api/ventas/12"), ("POST", "/api/ventas/12/anular")
        })
        {
            yield return [metodo, ruta, "Administrador", metodo == "GET" ? 200 : 202];
            yield return [metodo, ruta, "Cajero", ruta.EndsWith("/anular", StringComparison.Ordinal) ? 403 : metodo == "GET" ? 200 : 202];
            yield return [metodo, ruta, null, 401];
            yield return [metodo, ruta, "Desconocido", 403];
        }
    }

    [Theory]
    [MemberData(nameof(Permisos))]
    public async Task Middleware_aplica_las_politicas_a_los_cuatro_endpoints(string metodo, string ruta, string? rol, int estado)
    {
        await using var api = new ApiDePrueba();
        var cuerpo = ruta.EndsWith("/anular", StringComparison.Ordinal) ? """{"motivo":"Error"}""" : CrearJson;

        var respuesta = await api.EnviarAsync(metodo, ruta, cuerpo, rol);

        Assert.Equal(estado, respuesta.Estado);
        Assert.Equal(estado is 401 or 403 ? 0 : 1, api.Casos.TotalLlamadas);
    }

    [Theory]
    [InlineData(nameof(VentasController.Crear), Policies.RegistrarYConsultar)]
    [InlineData(nameof(VentasController.Listar), Policies.RegistrarYConsultar)]
    [InlineData(nameof(VentasController.Obtener), Policies.RegistrarYConsultar)]
    [InlineData(nameof(VentasController.Anular), Policies.Anular)]
    [InlineData(nameof(VentasController.DescuentoEstimado), Policies.RegistrarYConsultar)]
    public void Acciones_declaran_la_politica_contractual(string accion, string politica)
    {
        var atributo = Assert.Single(typeof(VentasController).GetMethod(accion)!.GetCustomAttributes(typeof(AuthorizeAttribute), false));
        Assert.Equal(politica, Assert.IsType<AuthorizeAttribute>(atributo).Policy);
    }

    [Theory]
    [InlineData("POST", "/api/ventas")]
    [InlineData("GET", "/api/ventas")]
    [InlineData("GET", "/api/ventas/12")]
    [InlineData("POST", "/api/ventas/12/anular")]
    public async Task Fail_sin_tipo_devuelve_400_y_conserva_el_mensaje_sin_clasificar_por_texto(string metodo, string ruta)
    {
        await using var api = new ApiDePrueba();
        api.Casos.Fallar = true;
        api.Casos.ErrorResultado = "Venta no encontrada.";

        var respuesta = await api.EnviarAsync(metodo, ruta,
            ruta.EndsWith("/anular", StringComparison.Ordinal) ? """{"motivo":"Error"}""" : CrearJson);

        VerificarProblema(respuesta, 400);
        Assert.Equal(api.Casos.ErrorResultado, respuesta.Json.GetProperty("detail").GetString());
    }

    public static IEnumerable<object[]> FallosClasificados()
    {
        foreach (var (metodo, ruta) in new[]
        {
            ("POST", "/api/ventas"), ("GET", "/api/ventas"),
            ("GET", "/api/ventas/12"), ("POST", "/api/ventas/12/anular")
        })
        foreach (var (tipo, estado, titulo) in new[]
        {
            (ErrorType.NoEncontrado, 404, "Recurso no encontrado."),
            (ErrorType.Conflicto, 409, "Conflicto de negocio."),
            (ErrorType.Validacion, 400, "Datos inválidos."),
            (ErrorType.NoDisponible, 503, "Servicio no disponible."),
            (ErrorType.Ninguno, 500, "Error interno."),
            ((ErrorType)999, 500, "Error interno.")
        })
            yield return [metodo, ruta, tipo, estado, titulo];
    }

    [Theory]
    [MemberData(nameof(FallosClasificados))]
    public async Task Cuatro_operaciones_mapean_el_tipo_y_generan_ProblemDetails(
        string metodo, string ruta, ErrorType tipo, int estado, string titulo)
    {
        await using var api = new ApiDePrueba();
        api.Casos.Fallar = true;
        api.Casos.TipoError = tipo;
        api.Casos.ErrorResultado = estado == 500 ? "Password=secreto-simulado" : "Mensaje de negocio con tildes y ñ.";

        var respuesta = await api.EnviarAsync(metodo, ruta,
            ruta.EndsWith("/anular", StringComparison.Ordinal) ? """{"motivo":"Error"}""" : CrearJson);

        VerificarProblema(respuesta, estado);
        Assert.Equal(titulo, respuesta.Json.GetProperty("title").GetString());
        Assert.Equal(1, api.Casos.TotalLlamadas);
        if (estado == 500)
            Assert.DoesNotContain("secreto-simulado", respuesta.Cuerpo);
        else
            Assert.Equal(api.Casos.ErrorResultado, respuesta.Json.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Excepcion_interna_se_traduce_en_un_problema_generico_sin_exponer_su_mensaje()
    {
        await using var api = new ApiDePrueba();
        api.Casos.Excepcion = new IOException("Server=interno;Password=secreto-simulado");

        var respuesta = await api.EnviarAsync("GET", "/api/ventas/12");

        VerificarProblema(respuesta, 500);
        Assert.DoesNotContain("secreto-simulado", respuesta.Cuerpo);
        Assert.DoesNotContain(nameof(IOException), respuesta.Cuerpo);
    }

    [Theory]
    [InlineData("POST", "/api/ventas")]
    [InlineData("GET", "/api/ventas")]
    [InlineData("GET", "/api/ventas/12")]
    public async Task Un_exito_sin_DTO_sigue_siendo_un_error_interno(string metodo, string ruta)
    {
        await using var api = new ApiDePrueba();
        api.Casos.Creada = null!;
        api.Casos.Pagina = null!;
        api.Casos.Detalle = null!;

        VerificarProblema(await api.EnviarAsync(metodo, ruta, CrearJson), 500);
    }

    [Theory]
    [InlineData("POST", "/api/ventas")]
    [InlineData("GET", "/api/ventas")]
    [InlineData("GET", "/api/ventas/12")]
    [InlineData("POST", "/api/ventas/12/anular")]
    public async Task Cancelacion_se_delega_y_no_se_convierte_en_HTTP_500(string metodo, string ruta)
    {
        await using var api = new ApiDePrueba();
        using var cancelacion = new CancellationTokenSource();
        api.Casos.AntesDeResponder = ct =>
        {
            Assert.Equal(cancelacion.Token, ct);
            cancelacion.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.CompletedTask;
        };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.EnviarAsync(metodo, ruta,
            ruta.EndsWith("/anular", StringComparison.Ordinal) ? """{"motivo":"Error"}""" : CrearJson,
            ct: cancelacion.Token));
    }

    [Fact]
    public async Task Descuento_estimado_devuelve_porcentaje_monto_total_etiqueta_y_pista()
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("GET", "/api/ventas/descuento-estimado?subtotal=455.00", rol: "Cajero");

        Assert.Equal(200, respuesta.Estado);
        Assert.Equal(3, respuesta.Json.GetProperty("porcentaje").GetInt32());
        Assert.Equal(13.65m, respuesta.Json.GetProperty("monto").GetDecimal());
        Assert.Equal(441.35m, respuesta.Json.GetProperty("total").GetDecimal());
        Assert.Equal("Descuento por compra de Bs. 200 o más (3 %): − Bs. 13,65", respuesta.Json.GetProperty("etiqueta").GetString());
        Assert.Equal("Agregue Bs. 45,00 más para obtener 5 % de descuento", respuesta.Json.GetProperty("pista").GetString());
        Assert.Equal(0, api.Casos.TotalLlamadas);
    }

    [Theory]
    [InlineData("")]
    [InlineData("?subtotal=-1")]
    [InlineData("?subtotal=10.001")]
    [InlineData("?subtotal=100000000")]
    public async Task Descuento_estimado_rechaza_un_subtotal_no_valido(string consulta)
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("GET", "/api/ventas/descuento-estimado" + consulta);

        VerificarProblema(respuesta, 400);
    }

    [Fact]
    public async Task Descuento_estimado_exige_sesion()
    {
        await using var api = new ApiDePrueba();

        var respuesta = await api.EnviarAsync("GET", "/api/ventas/descuento-estimado?subtotal=200", rol: null);

        Assert.Equal(401, respuesta.Estado);
    }

    private static void VerificarProblema(Respuesta respuesta, int estado)
    {
        Assert.Equal(estado, respuesta.Estado);
        Assert.StartsWith("application/problem+json", respuesta.ContentType);
        Assert.Equal(estado, respuesta.Json.GetProperty("status").GetInt32());
        Assert.False(string.IsNullOrWhiteSpace(respuesta.Json.GetProperty("title").GetString()));
        Assert.EndsWith(".", respuesta.Json.GetProperty("detail").GetString());
    }

    private sealed record Respuesta(int Estado, string? ContentType, string Cuerpo)
    {
        public JsonElement Json
        {
            get { using var documento = JsonDocument.Parse(Cuerpo); return documento.RootElement.Clone(); }
        }
    }

    private sealed class ApiDePrueba : IAsyncDisposable
    {
        private readonly WebApplication app;
        private readonly RequestDelegate pipeline;
        public CasosDePrueba Casos { get; } = new();
        public ApiDePrueba()
        {
            var builder = WebApplication.CreateBuilder(new WebApplicationOptions
            {
                ApplicationName = typeof(VentasController).Assembly.FullName,
                EnvironmentName = "Pruebas"
            });
            builder.Configuration.Sources.Clear();
            builder.Logging.ClearProviders();
            builder.Host.UseDefaultServiceProvider(o => { o.ValidateScopes = true; o.ValidateOnBuild = true; });
            builder.Services.AddControllers().AddApplicationPart(typeof(VentasController).Assembly);
            builder.Services.AddAuthentication("Pruebas").AddScheme<AuthenticationSchemeOptions, AutenticacionDePrueba>("Pruebas", _ => { });
            builder.Services.AgregarAutorizacionVentas();
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<IUsuarioActual, UsuarioActualHttp>();
            builder.Services.AddScoped<ICrearVenta>(_ => Casos);
            builder.Services.AddScoped<IConsultarVentas>(_ => Casos);
            builder.Services.AddScoped<IAnularVenta>(_ => Casos);
            app = builder.Build();
            IApplicationBuilder aplicacion = app;
            aplicacion.UseRouting();
            aplicacion.UseAuthentication();
            aplicacion.UseAuthorization();
            aplicacion.UseEndpoints(endpoints => endpoints.MapControllers());
            pipeline = aplicacion.Build();
        }

        public async Task<Respuesta> EnviarAsync(string metodo, string ruta, string? cuerpo = null,
            string? rol = "Administrador", CancellationToken ct = default)
        {
            using var alcance = app.Services.CreateScope();
            await using var entrada = new MemoryStream(cuerpo is null ? [] : Encoding.UTF8.GetBytes(cuerpo));
            await using var salida = new MemoryStream();
            var contexto = new DefaultHttpContext { RequestServices = alcance.ServiceProvider, RequestAborted = ct };
            contexto.Features.Set<IHttpRequestBodyDetectionFeature>(new DeteccionCuerpo(cuerpo is not null));
            contexto.Request.Method = metodo;
            var separador = ruta.IndexOf('?');
            contexto.Request.Path = separador < 0 ? ruta : ruta[..separador];
            contexto.Request.QueryString = separador < 0 ? QueryString.Empty : new QueryString(ruta[separador..]);
            contexto.Request.Scheme = "http";
            contexto.Request.Host = new HostString("ventas.pruebas");
            contexto.Request.ContentType = "application/json";
            contexto.Request.ContentLength = entrada.Length;
            contexto.Request.Body = entrada;
            contexto.Response.Body = salida;
            if (rol is not null) contexto.Request.Headers["X-Rol-Prueba"] = rol;
            var accesor = alcance.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
            var anterior = accesor.HttpContext;
            try
            {
                accesor.HttpContext = contexto;
                await pipeline(contexto);
                return new Respuesta(contexto.Response.StatusCode, contexto.Response.ContentType, Encoding.UTF8.GetString(salida.ToArray()));
            }
            finally { accesor.HttpContext = anterior; }
        }
        public ValueTask DisposeAsync() => app.DisposeAsync();
    }

    private sealed class DeteccionCuerpo(bool existe) : IHttpRequestBodyDetectionFeature
    {
        public bool CanHaveBody => existe;
    }

    private sealed class AutenticacionDePrueba(IOptionsMonitor<AuthenticationSchemeOptions> opciones,
        ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<AuthenticationSchemeOptions>(opciones, logger, encoder)
    {
        protected override Task<AuthenticateResult> HandleAuthenticateAsync()
        {
            var rol = Request.Headers["X-Rol-Prueba"].ToString();
            if (rol.Length == 0) return Task.FromResult(AuthenticateResult.NoResult());
            var identidad = new ClaimsIdentity(
            [
                new Claim(ClaimTypes.Role, rol),
                new Claim("preferred_username", "caja.autenticada")
            ], Scheme.Name);
            return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identidad), Scheme.Name)));
        }
    }

    private sealed class CasosDePrueba : ICrearVenta, IConsultarVentas, IAnularVenta
    {
        public int Creaciones;
        public int Listados;
        public int Consultas;
        public int Anulaciones;
        public int TotalLlamadas => Creaciones + Listados + Consultas + Anulaciones;
        public CrearVentaCommand? Comando;
        public ListarVentasQuery? Consulta;
        public int IdConsultado;
        public int IdAnulado;
        public string? UsuarioCreacion;
        public string? UsuarioAnulacion;
        public string? Motivo;
        public bool Fallar;
        public ErrorType? TipoError;
        public string ErrorResultado = "Error de prueba.";
        public Exception? Excepcion;
        public Func<CancellationToken, Task>? AntesDeResponder;
        public VentaCreadaDto Creada = new(12, "V-PRUEBA-0012", "Pendiente");
        public PaginaResultado<VentaResumenDto> Pagina = new(
        [
            new(12, "V-PRUEBA-0012", new DateTime(2026, 12, 7), 4, "Cliente ñ", 19m, "Pendiente", "caja.autenticada"),
            new(11, "V-PRUEBA-0011", new DateTime(2026, 12, 6), 4, "Cliente ñ", 10m, "Confirmada", "otra.caja")
        ], 1, 10, 2, 1);
        public VentaDetalleDto Detalle = new(12, "V-PRUEBA-0012", new DateTime(2026, 12, 7), 4, "Cliente ñ",
            19m, 0m, 19m, "Pendiente", "caja.autenticada", null, [new(3, "Café ñ", 2, 9.50m, 19m)]);

        private async Task Preparar(CancellationToken ct)
        {
            if (AntesDeResponder is not null) await AntesDeResponder(ct);
            ct.ThrowIfCancellationRequested();
            if (Excepcion is not null) throw Excepcion;
        }
        public async Task<Result<VentaCreadaDto>> EjecutarAsync(CrearVentaCommand comando, string usuario, CancellationToken ct)
        {
            Creaciones++; Comando = comando; UsuarioCreacion = usuario;
            await Preparar(ct);
            return Fallar ? Fallo<VentaCreadaDto>() : Result<VentaCreadaDto>.Ok(Creada);
        }
        public async Task<Result<PaginaResultado<VentaResumenDto>>> ListarAsync(ListarVentasQuery consulta, CancellationToken ct)
        {
            Listados++; Consulta = consulta;
            await Preparar(ct);
            return Fallar ? Fallo<PaginaResultado<VentaResumenDto>>() : Result<PaginaResultado<VentaResumenDto>>.Ok(Pagina);
        }
        public async Task<Result<VentaDetalleDto>> ObtenerAsync(int ventaId, CancellationToken ct)
        {
            Consultas++; IdConsultado = ventaId;
            await Preparar(ct);
            return Fallar ? Fallo<VentaDetalleDto>() : Result<VentaDetalleDto>.Ok(Detalle);
        }
        public async Task<Result> EjecutarAsync(int ventaId, string motivo, string usuario, CancellationToken ct)
        {
            Anulaciones++; IdAnulado = ventaId; Motivo = motivo; UsuarioAnulacion = usuario;
            await Preparar(ct);
            return Fallar ? TipoError is { } tipo ? Result.Fail(ErrorResultado, tipo) : Result.Fail(ErrorResultado) : Result.Ok();
        }

        private Result<T> Fallo<T>() => TipoError is { } tipo
            ? Result<T>.Fail(ErrorResultado, tipo)
            : Result<T>.Fail(ErrorResultado);
    }
}
