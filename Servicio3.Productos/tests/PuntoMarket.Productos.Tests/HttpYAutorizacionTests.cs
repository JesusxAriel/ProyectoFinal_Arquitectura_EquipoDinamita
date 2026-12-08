using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using PuntoMarket.Productos.Adapters.In.Api.Integrations;
using PuntoMarket.Productos.Application.Ports.Out;
using Npgsql;
using PuntoMarket.Productos.Domain;
namespace PuntoMarket.Productos.Tests;

public class HttpYAutorizacionTests
{
    [Theory] [InlineData(404,"Producto.ProveedorNoEncontrado")] [InlineData(503,"Proveedor.NoDisponible")]
    [InlineData(401,"Proveedor.NoDisponible")] [InlineData(403,"Proveedor.NoDisponible")]
    public async Task ProveedorDistingueErrores(int status,string code) {
        var adapter=Adapter(status,"{}"); var r=await adapter.ValidarActivoAsync("p1",default);
        Assert.Equal(code,r.Error.Code);
    }
    [Theory] [InlineData("{\"id\":\"p1\",\"estaActivo\":true}",true)]
    [InlineData("{\"id\":\"p1\",\"estaActivo\":false}",false)] [InlineData("{}",false)]
    [InlineData("{\"id\":\"p1\"}",false)] [InlineData("{\"id\":\"otro\",\"estaActivo\":true}",false)]
    public async Task ProveedorNoAsumeActivo(string body,bool success) {
        Assert.Equal(success,(await Adapter(200,body).ValidarActivoAsync("p1",default)).IsSuccess);
    }
    private static ProveedorApiAdapter Adapter(int status,string body) {
        var context=new DefaultHttpContext(); context.Request.Headers.Authorization="Bearer token-prueba";
        return new(new HttpClient(new Handler(status,body)){BaseAddress=new Uri("http://proveedores.test/")},new HttpContextAccessor{HttpContext=context});
    }
    private sealed class Handler(int status,string body):HttpMessageHandler {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage req,CancellationToken ct) {
            Assert.Equal("Bearer token-prueba",req.Headers.Authorization?.ToString());
            Assert.Equal("/api/proveedores/p1",req.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage((HttpStatusCode)status){Content=new StringContent(body,System.Text.Encoding.UTF8,"application/json")});
        }
    }
    [Fact] public async Task SinJwtRechazaYSaludEsAnonima() {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/productos")).StatusCode);
        Assert.Equal(HttpStatusCode.OK,(await client.GetAsync("/api/salud")).StatusCode);
    }
    [Theory] [InlineData("Cajero",403)] [InlineData("Administrador",201)]
    public async Task JwtRealAplicaPermisos(string rol,int expected) {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token(rol));
        Assert.Equal(HttpStatusCode.OK,(await client.GetAsync("/api/productos")).StatusCode);
        Assert.Equal((HttpStatusCode)expected,(await client.PostAsJsonAsync("/api/productos",ReglasYCasesTests.Datos)).StatusCode);
        Assert.Equal((HttpStatusCode)(rol=="Cajero"?403:200),(await client.PutAsJsonAsync("/api/productos/1",ReglasYCasesTests.Datos)).StatusCode);
        Assert.Equal((HttpStatusCode)(rol=="Cajero"?403:204),(await client.DeleteAsync("/api/productos/1")).StatusCode);
    }
    [Theory] [InlineData("otra-audiencia","https://identity.test")] [InlineData("productos-api","https://otro.test")]
    public async Task JwtConIssuerOAudienciaIncorrectosEsRechazado(string audience,string issuer) {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Administrador",audience,issuer));
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/productos")).StatusCode);
    }
    [Fact] public async Task DataSourceTieneLifetimeSingleton() {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        using var a=host.Services.CreateScope(); using var b=host.Services.CreateScope();
        Assert.Same(a.ServiceProvider.GetRequiredService<NpgsqlDataSource>(),b.ServiceProvider.GetRequiredService<NpgsqlDataSource>());
    }
    [Theory] [InlineData(0)] [InlineData(50)]
    public async Task AltaExponeStockInicial(int stock) {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Administrador"));
        using var respuesta=await client.PostAsJsonAsync("/api/productos",ReglasYCasesTests.Datos with{Stock=stock});
        Assert.Equal(HttpStatusCode.Created,respuesta.StatusCode);
        Assert.EndsWith("/api/productos/1",respuesta.Headers.Location!.AbsolutePath);
        Assert.Equal(stock,(await respuesta.Content.ReadFromJsonAsync<Producto>())!.Stock);
    }
    [Fact] public async Task ConsultasExponenStockConPermisoDeLectura() {
        await using var host=new ApiFactory(50); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Cajero"));
        using var detalle=await client.GetAsync("/api/productos/1");
        Assert.Equal(HttpStatusCode.OK,detalle.StatusCode);
        Assert.Equal(50,(await detalle.Content.ReadFromJsonAsync<Producto>())!.Stock);
        using var lista=await client.GetAsync("/api/productos");
        Assert.Equal(HttpStatusCode.OK,lista.StatusCode);
        var pagina=await lista.Content.ReadFromJsonAsync<PuntoMarket.Productos.Application.PaginaResultado<Producto>>();
        Assert.Equal(50,Assert.Single(pagina!.Items).Stock);
    }
    [Theory] [InlineData("POST")] [InlineData("PUT")]
    public async Task StockNegativoEnApiDevuelveValidacionDeCampo(string metodo) {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Administrador"));
        using var solicitud=new HttpRequestMessage(new HttpMethod(metodo),metodo=="POST"?"/api/productos":"/api/productos/1") {
            Content=JsonContent.Create(ReglasYCasesTests.Datos with{Stock=-1})
        };
        using var respuesta=await client.SendAsync(solicitud);
        Assert.Equal(HttpStatusCode.BadRequest,respuesta.StatusCode);
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Producto.StockInvalido",json.RootElement.GetProperty("code").GetString());
        Assert.Equal("El stock debe ser un entero mayor o igual a cero.",
            json.RootElement.GetProperty("errors").GetProperty("stock")[0].GetString());
    }
    [Theory] [InlineData("1.5")] [InlineData("2147483648")] [InlineData("\"texto\"")]
    public async Task StockConTipoIncompatibleDevuelve400(string stockJson) {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Administrador"));
        var cuerpo=JsonSerializer.SerializeToNode(ReglasYCasesTests.Datos,new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        cuerpo["stock"]=JsonNode.Parse(stockJson);
        using var respuesta=await client.PostAsJsonAsync("/api/productos",cuerpo);
        Assert.Equal(HttpStatusCode.BadRequest,respuesta.StatusCode);
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("Solicitud.Invalida",json.RootElement.GetProperty("code").GetString());
    }
    [Fact] public async Task ClienteAnteriorSinStockCreaEnCeroYEditaSinCambiarInventario() {
        await using var host=new ApiFactory(50); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Administrador"));
        var cuerpo=JsonSerializer.SerializeToNode(ReglasYCasesTests.Datos,new JsonSerializerOptions(JsonSerializerDefaults.Web))!.AsObject();
        Assert.True(cuerpo.Remove("stock"));
        using var alta=await client.PostAsJsonAsync("/api/productos",cuerpo);
        Assert.Equal(HttpStatusCode.Created,alta.StatusCode);
        Assert.Equal(0,(await alta.Content.ReadFromJsonAsync<Producto>())!.Stock);
        using var edicion=await client.PutAsJsonAsync("/api/productos/1",cuerpo);
        Assert.Equal(HttpStatusCode.OK,edicion.StatusCode);
        Assert.Equal(50,(await edicion.Content.ReadFromJsonAsync<Producto>())!.Stock);
    }
    [Theory] [InlineData(0,409)] [InlineData(40,409)] [InlineData(50,200)]
    public async Task EdicionExplicitaComparaStockSinAjustarlo(int stock,int estado) {
        await using var host=new ApiFactory(50); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Administrador"));
        using var respuesta=await client.PutAsJsonAsync("/api/productos/1",ReglasYCasesTests.Datos with{Stock=stock});
        Assert.Equal((HttpStatusCode)estado,respuesta.StatusCode);
        if(estado==200) Assert.Equal(50,(await respuesta.Content.ReadFromJsonAsync<Producto>())!.Stock);
        else {
            using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
            Assert.Equal("Producto.StockDesactualizado",json.RootElement.GetProperty("code").GetString());
        }
    }
    [Theory] [InlineData("Cajero")] [InlineData("Administrador")]
    public async Task CodigoSugeridoRespondeAUsuariosAutenticados(string rol) {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token(rol));
        using var respuesta=await client.GetAsync("/api/productos/codigo-sugerido?nombre="+Uri.EscapeDataString("Plátano"));
        Assert.Equal(HttpStatusCode.OK,respuesta.StatusCode);
        using var json=JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync());
        Assert.Equal("PLA-001",json.RootElement.GetProperty("codigo").GetString());
    }
    [Theory] [InlineData("")] [InlineData("?nombre=%20%20")]
    public async Task CodigoSugeridoExigeUnNombre(string consulta) {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        client.DefaultRequestHeaders.Authorization=new("Bearer",host.Token("Administrador"));
        using var respuesta=await client.GetAsync("/api/productos/codigo-sugerido"+consulta);
        Assert.Equal(HttpStatusCode.BadRequest,respuesta.StatusCode);
    }
    [Fact] public async Task CodigoSugeridoSinSesionEsRechazado() {
        await using var host=new ApiFactory(); using var client=host.CreateClient();
        Assert.Equal(HttpStatusCode.Unauthorized,(await client.GetAsync("/api/productos/codigo-sugerido?nombre=Arroz")).StatusCode);
    }
    private sealed class ApiFactory(int stockInicial=0):WebApplicationFactory<Program> {
        private readonly SymmetricSecurityKey key=new(System.Security.Cryptography.RandomNumberGenerator.GetBytes(64));
        protected override void ConfigureWebHost(IWebHostBuilder builder) {
            builder.ConfigureAppConfiguration((_,c)=>c.AddInMemoryCollection(new Dictionary<string,string?>{
                ["Productos:InitializeOnStartup"]="false",["ConnectionStrings:PostgresConnection"]="Host=localhost;Database=no_conectar;Username=test",
                ["Authentication:Jwt:Authority"]="https://identity.test",["Authentication:Jwt:Audience"]="productos-api"
            }));
            builder.ConfigureServices(s=>{
                s.RemoveAll<IHostedService>();
                s.AddScoped<IProductoRepository>(_=>new ReglasYCasesTests.Repo{Stock=stockInicial});
                s.AddScoped<IProveedorApiClient,ReglasYCasesTests.Proveedor>();
                s.PostConfigure<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme,o=>{
                    o.Configuration=new OpenIdConnectConfiguration{Issuer="https://identity.test"};
                    o.Configuration.SigningKeys.Add(key);
                    o.ConfigurationManager=new Microsoft.IdentityModel.Protocols.StaticConfigurationManager<OpenIdConnectConfiguration>(o.Configuration);
                    o.TokenValidationParameters.ValidIssuer="https://identity.test";
                });
            });
        }
        public string Token(string role,string audience="productos-api",string issuer="https://identity.test") => new JwtSecurityTokenHandler().WriteToken(
            new JwtSecurityToken(issuer,audience,[new Claim("sub","sub-de-prueba"),new Claim("preferred_username","usuario-de-prueba"),new Claim("realm_access","{\"roles\":[\""+role+"\"]}")],
                expires:DateTime.UtcNow.AddMinutes(5),signingCredentials:new SigningCredentials(key,SecurityAlgorithms.HmacSha256)));
    }
}
