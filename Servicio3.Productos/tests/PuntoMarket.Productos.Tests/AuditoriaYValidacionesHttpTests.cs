using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using Npgsql;
using PuntoMarket.Productos.Adapters.In.Api.Security;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;
using Entorno = PuntoMarket.Productos.Tests.PostgresStockCrudTests.Entorno;

namespace PuntoMarket.Productos.Tests;

public sealed class AuditoriaYValidacionesHttpTests
{
    private sealed class ApiAuditada(NpgsqlDataSource? source = null) : WebApplicationFactory<Program>
    {
        private readonly SymmetricSecurityKey key = new(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
        public ReglasYCasesTests.Repo Repo { get; } = new();
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Productos:InitializeOnStartup"] = "false",
                ["ConnectionStrings:PostgresConnection"] = "Host=127.0.0.1;Port=1;Database=no_conectar;Username=test",
                ["Authentication:Jwt:Authority"] = "https://identity.test",
                ["Authentication:Jwt:Audience"] = "productos-api"
            }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IHostedService>();
                if (source is null) services.AddSingleton<IProductoRepository>(Repo);
                else { services.RemoveAll<NpgsqlDataSource>(); services.AddSingleton(source); }
                services.AddScoped<IProveedorApiClient, ReglasYCasesTests.Proveedor>();
                services.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme, options =>
                {
                    var config = new OpenIdConnectConfiguration { Issuer = "https://identity.test" };
                    config.SigningKeys.Add(key);
                    options.Configuration = config;
                    options.ConfigurationManager = new Microsoft.IdentityModel.Protocols.StaticConfigurationManager<OpenIdConnectConfiguration>(config);
                    options.TokenValidationParameters.ValidIssuer = config.Issuer;
                });
            });
        }

        public void Autenticar(HttpClient client, string? username)
        {
            var claims = new List<Claim>
            {
                new("sub", "identificador-distinto-del-actor"), new("realm_access", "{\"roles\":[\"Administrador\"]}")
            };
            if (username is not null) claims.Add(new("preferred_username", username));
            var token = new JwtSecurityToken("https://identity.test", "productos-api", claims,
                expires: DateTime.UtcNow.AddMinutes(5), signingCredentials: new(key, SecurityAlgorithms.HmacSha256));
            client.DefaultRequestHeaders.Authorization = new("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
        }
    }

    [Theory]
    [InlineData("costo", "\"texto\"")]
    [InlineData("precioVenta", "1e100")]
    [InlineData("categoriaId", "1.5")]
    [InlineData("empaqueId", "2147483648")]
    public async Task TiposNumericosIncompatiblesDevuelven400SinPersistir(string campo, string valor)
    {
        await using var host = new ApiAuditada();
        using var client = host.CreateClient(); host.Autenticar(client, "admin.prueba");
        var body = Cuerpo(ReglasYCasesTests.Datos);
        body[campo] = JsonNode.Parse(valor);
        using var response = await client.PostAsJsonAsync("/api/productos", body);
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Solicitud.Invalida", json.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, host.Repo.Escrituras);
    }

    [Fact]
    public async Task ApiNormalizaAntesDeDelegarConservandoTildesYSimbolos()
    {
        await using var host = new ApiAuditada();
        using var client = host.CreateClient(); host.Autenticar(client, "admin.prueba");
        using var response = await client.PostAsJsonAsync("/api/productos", ReglasYCasesTests.Datos with
        { Codigo = " sku-1 ", Nombre = "  Café  con  piña 😀  ", ProveedorId = " proveedor-externo " });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Equal("SKU-1", host.Repo.DatosGuardados!.Codigo);
        Assert.Equal("Café con piña 😀", host.Repo.DatosGuardados.Nombre);
        Assert.Equal("proveedor-externo", host.Repo.DatosGuardados.ProveedorId);
        Assert.Equal("admin.prueba", host.Repo.Actor);
    }

    [PostgresFact]
    public async Task JwtControladoAuditaAltaEdicionHistorialYBajaSinAceptarActorDelCuerpo()
    {
        await using var e = await Entorno.CrearAsync();
        await using var host = new ApiAuditada(e.Source);
        using var client = host.CreateClient(); host.Autenticar(client, "leo.creador");
        Assert.Equal("preferred_username", host.Services.GetRequiredService<IOptions<AuthSettings>>().Value.UserIdClaim);
        var datos = await e.DatosAsync("AUDITORIA", 50);
        var body = Cuerpo(datos);
        AgregarActorFalso(body);
        var inicio = DateTime.UtcNow.AddMinutes(-1);
        using var alta = await client.PostAsJsonAsync("/api/productos", body);
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var creado = (await alta.Content.ReadFromJsonAsync<Producto>())!;
        Assert.Equal("leo.creador", creado.IdUsuarioCreacion);
        Assert.Null(creado.IdUsuarioActualizacion);
        Assert.Null(creado.FechaActualizacion);
        Assert.Equal(DateTimeKind.Utc, creado.FechaCreacion.Kind);
        Assert.InRange(creado.FechaCreacion, inicio, DateTime.UtcNow.AddMinutes(1));

        host.Autenticar(client, "leo.editor");
        body = Cuerpo(datos with { PrecioVenta = 16, MotivoCambioPrecio = "  Ajuste comercial  ", Stock = null });
        AgregarActorFalso(body);
        using var editar = await client.PutAsJsonAsync($"/api/productos/{creado.Id}", body);
        Assert.Equal(HttpStatusCode.OK, editar.StatusCode);
        var editado = (await editar.Content.ReadFromJsonAsync<Producto>())!;
        Assert.Equal("leo.creador", editado.IdUsuarioCreacion);
        Assert.Equal("leo.editor", editado.IdUsuarioActualizacion);
        Assert.Equal(creado.FechaCreacion, editado.FechaCreacion);
        Assert.NotNull(editado.FechaActualizacion);
        Assert.Equal(DateTimeKind.Utc, editado.FechaActualizacion.Value.Kind);
        Assert.True(editado.FechaActualizacion >= creado.FechaCreacion);
        Assert.Equal(50, editado.Stock);
        await using (var historial = e.Source.CreateCommand("SELECT usuario_id,motivo,precio_anterior,precio_nuevo,fecha FROM historial_precio WHERE producto_id=@id"))
        {
            historial.Parameters.AddWithValue("id", creado.Id);
            await using var reader = await historial.ExecuteReaderAsync();
            Assert.True(await reader.ReadAsync());
            Assert.Equal("leo.editor", reader.GetString(0));
            Assert.Equal("Ajuste comercial", reader.GetString(1));
            Assert.Equal(15m, reader.GetDecimal(2)); Assert.Equal(16m, reader.GetDecimal(3));
            Assert.Equal(editado.FechaActualizacion, reader.GetDateTime(4));
            Assert.False(await reader.ReadAsync());
        }

        host.Autenticar(client, "leo.baja");
        using var request = new HttpRequestMessage(HttpMethod.Delete, $"/api/productos/{creado.Id}") { Content = JsonContent.Create(new { usuario = "intruso" }) };
        using var baja = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.NoContent, baja.StatusCode);
        var desactivado = (await e.Repo.ObtenerAsync(creado.Id, default)).Value;
        Assert.False(desactivado.EstaActivo);
        Assert.Equal("leo.creador", desactivado.IdUsuarioCreacion);
        Assert.Equal("leo.baja", desactivado.IdUsuarioActualizacion);
        Assert.True(desactivado.FechaActualizacion >= editado.FechaActualizacion);
        Assert.Equal(creado.FechaCreacion, desactivado.FechaCreacion);
        Assert.Equal(50, desactivado.Stock);
        // El contrato vigente no ofrece reactivación; no se inventa un endpoint ni una auditoría.
        using var reactivar = await client.PatchAsync($"/api/productos/{creado.Id}/reactivar", JsonContent.Create(new { }));
        Assert.Equal(HttpStatusCode.NotFound, reactivar.StatusCode);
        Assert.False((await e.Repo.ObtenerAsync(creado.Id, default)).Value.EstaActivo);
    }

    [PostgresFact]
    public async Task SinPreferredUsernameNoSeUsaSubNiActorEnviadoYNoSeEscribeEnPostgres()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = await e.DatosAsync("SIN-ACTOR", 50);
        var creado = (await e.Repo.CrearAsync(datos, "creador-fixture", default)).Value;
        await using var host = new ApiAuditada(e.Source);
        using var client = host.CreateClient();
        foreach (var claim in new string?[] { null, "   " })
        {
            host.Autenticar(client, claim);
            using var lectura = await client.GetAsync($"/api/productos/{creado.Id}");
            Assert.Equal(HttpStatusCode.OK, lectura.StatusCode);
            foreach (var metodo in new[] { HttpMethod.Post, HttpMethod.Put, HttpMethod.Delete })
            {
                var body = Cuerpo(datos with { Codigo = "NO-GUARDAR" }); AgregarActorFalso(body);
                using var request = new HttpRequestMessage(metodo, metodo == HttpMethod.Post ? "/api/productos" : $"/api/productos/{creado.Id}") { Content = JsonContent.Create(body) };
                using var response = await client.SendAsync(request);
                Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
                using var error = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                Assert.Equal("Usuario.NoAutenticado", error.RootElement.GetProperty("code").GetString());
            }
        }
        Assert.Equal(creado, (await e.Repo.ObtenerAsync(creado.Id, default)).Value);
        await using var contar = e.Source.CreateCommand("SELECT (SELECT count(*) FROM producto), (SELECT count(*) FROM historial_precio)");
        await using var reader = await contar.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync()); Assert.Equal(1L, reader.GetInt64(0)); Assert.Equal(0L, reader.GetInt64(1));
    }

    [PostgresFact]
    public async Task PersistenciaValidaDecimalesCatalogosDuplicadosYBusquedaLiteralNormalizada()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = (await e.DatosAsync(" sku-unico ", 0)) with { Nombre = "  Café  con  piña %_ 😀  " };
        var creado = await e.Repo.CrearAsync(datos, "admin.prueba", default);
        Assert.True(creado.IsSuccess, creado.Error.Message);
        Assert.Equal("SKU-UNICO", creado.Value.Codigo);
        Assert.Equal("Café con piña %_ 😀", creado.Value.Nombre);
        Assert.Equal("Producto.CodigoDuplicado", (await e.Repo.CrearAsync(datos, "otro", default)).Error.Code);
        Assert.Equal("Producto.CatalogoInvalido", (await e.Repo.CrearAsync(datos with { Codigo = "CAT", CategoriaId = int.MaxValue }, "admin", default)).Error.Code);
        Assert.Equal("Producto.CatalogoInvalido", (await e.Repo.CrearAsync(datos with { Codigo = "EMP", EmpaqueId = int.MaxValue }, "admin", default)).Error.Code);
        foreach (var invalido in new[] { datos with { Costo = 0 }, datos with { Costo = 10.001m }, datos with { PrecioVenta = 9 },
            datos with { PrecioVenta = 15.001m }, datos with { Costo = 10000000000m, PrecioVenta = 10000000000m } })
            Assert.Equal(ErrorType.Validation, (await e.Repo.CrearAsync(invalido, "admin", default)).Error.Type);
        var limite = await e.Repo.CrearAsync(datos with { Codigo = "LIMITE", Nombre = "Producto de límite", Costo = 9999999999.99m, PrecioVenta = 9999999999.99m }, "admin", default);
        Assert.True(limite.IsSuccess);
        var busqueda = await e.Repo.ListarAsync(new(Busqueda: "  %_  "), default);
        Assert.Equal(creado.Value.Id, Assert.Single(busqueda.Value.Items).Id);
        Assert.Equal(2, (await e.Repo.ListarAsync(new(Busqueda: new string(' ', 151)), default)).Value.Total);
        // numeric(12,2) redondea SQL directo; el dominio impide esa pérdida de precisión en la API.
        await using var redondeo = e.Source.CreateCommand("SELECT CAST(10.001 AS numeric(12,2))");
        Assert.Equal(10.00m, await redondeo.ExecuteScalarAsync());
    }

    [Theory]
    [InlineData("Arroz  \t  1 kg")]
    [InlineData("Arroz  \n  1 kg")]
    [InlineData("Arroz  \u0000  1 kg")]
    public async Task ApiRechazaControlesInterioresSinConvertirlosEnEspacios(string nombre)
    {
        await using var host = new ApiAuditada();
        using var client = host.CreateClient(); host.Autenticar(client, "admin.prueba");
        using var response = await client.PostAsJsonAsync("/api/productos", ReglasYCasesTests.Datos with { Nombre = nombre });
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("Producto.NombreInvalido", json.RootElement.GetProperty("code").GetString());
        Assert.Equal(0, host.Repo.Escrituras);
    }

    [PostgresFact]
    public async Task ApiNormalizaAltaYEdicionSinMigrarNombresHistoricos()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = await e.DatosAsync("NOMBRE-HISTORICO", 50);
        var historico = (await e.Repo.CrearAsync(datos, "fixture", default)).Value;
        await using (var guardar = e.Source.CreateCommand("UPDATE producto SET nombre=@nombre WHERE id=@id"))
        {
            guardar.Parameters.AddWithValue("nombre", "Nombre  histórico");
            guardar.Parameters.AddWithValue("id", historico.Id);
            await guardar.ExecuteNonQueryAsync();
        }
        await e.Initializer.InicializarAsync(true);
        await using var host = new ApiAuditada(e.Source);
        using var client = host.CreateClient(); host.Autenticar(client, "admin.prueba");
        using var alta = await client.PostAsJsonAsync("/api/productos", datos with { Codigo = "NOMBRE-NUEVO", Nombre = "  Arroz   1 kg  " });
        Assert.Equal(HttpStatusCode.Created, alta.StatusCode);
        var creado = (await alta.Content.ReadFromJsonAsync<Producto>())!;
        Assert.Equal("Arroz 1 kg", creado.Nombre);
        Assert.Equal("Arroz 1 kg", (await e.Repo.ObtenerAsync(creado.Id, default)).Value.Nombre);
        using var edicion = await client.PutAsJsonAsync($"/api/productos/{creado.Id}", datos with {
            Codigo = "NOMBRE-NUEVO", Nombre = "  " + new string('ñ', 148) + "   X  ", Stock = null });
        Assert.Equal(HttpStatusCode.OK, edicion.StatusCode);
        var editado = (await edicion.Content.ReadFromJsonAsync<Producto>())!;
        Assert.Equal(new string('ñ', 148) + " X", editado.Nombre);
        Assert.Equal(50, editado.Stock);
        Assert.Equal(editado.Nombre, (await e.Repo.ObtenerAsync(creado.Id, default)).Value.Nombre);
        using var consulta = await client.GetAsync($"/api/productos/{historico.Id}");
        Assert.Equal("Nombre  histórico", (await consulta.Content.ReadFromJsonAsync<Producto>())!.Nombre);
    }

    private static JsonObject Cuerpo(DatosProducto datos) => JsonSerializer.SerializeToNode(datos, new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
    private static void AgregarActorFalso(JsonObject body)
    {
        body["idUsuarioCreacion"] = "intruso"; body["idUsuarioActualizacion"] = "intruso"; body["usuario"] = "intruso";
        body["fechaCreacion"] = "2001-01-01T00:00:00Z"; body["fechaActualizacion"] = "2001-01-01T00:00:00Z";
    }
}
