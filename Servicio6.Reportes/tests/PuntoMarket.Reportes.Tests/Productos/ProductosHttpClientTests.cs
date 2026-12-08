using System.Net;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Infrastructure.Productos;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Productos;

public class ProductosHttpClientTests
{
    [Fact]
    public async Task Recorre_las_paginas_reenvia_el_token_y_devuelve_la_categoria_de_cada_producto()
    {
        var servidor = new Servidor(ruta => ruta switch
        {
            "/api/productos/catalogos" => """{"categorias":[{"id":1,"nombre":"Abarrotes"},{"id":2,"nombre":"Limpieza"}]}""",
            "/api/productos?estado=Todos&pagina=1&tamanoPagina=100" => """{"items":[{"id":5,"categoriaId":1}],"totalPaginas":2}""",
            "/api/productos?estado=Todos&pagina=2&tamanoPagina=100" => """{"items":[{"id":9,"categoriaId":2}],"totalPaginas":2}""",
            _ => null
        });

        var r = await Crear(servidor).CategoriasDeAsync([5, 9], CancellationToken.None);

        Assert.True(r.IsOk);
        Assert.Equal("Abarrotes", r.Value[5]);
        Assert.Equal("Limpieza", r.Value[9]);
        Assert.Equal(3, servidor.Autorizaciones.Count);
        Assert.All(servidor.Autorizaciones, a => Assert.Equal("Bearer prueba", a));
    }

    [Fact]
    public async Task Si_Productos_falla_devuelve_un_mensaje_claro()
    {
        var r = await Crear(new Servidor(_ => null)).CategoriasDeAsync([5], CancellationToken.None);

        Assert.True(r.IsFail);
        Assert.Equal(ProductosHttpClient.MensajeNoDisponible, r.Error);
    }

    private static ProductosHttpClient Crear(Servidor servidor) => new(
        new HttpClient(servidor) { BaseAddress = new Uri("http://productos-ms/") },
        new Autorizacion(),
        NullLogger<ProductosHttpClient>.Instance);

    private sealed class Autorizacion : IAutorizacionActual
    {
        public string? Encabezado => "Bearer prueba";
    }

    private sealed class Servidor(Func<string, string?> responder) : HttpMessageHandler
    {
        public List<string> Autorizaciones { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Autorizaciones.Add(request.Headers.Authorization?.ToString() ?? "");
            var cuerpo = responder(request.RequestUri!.PathAndQuery);
            return Task.FromResult(cuerpo is null
                ? new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
                : new HttpResponseMessage { Content = new StringContent(cuerpo, Encoding.UTF8, "application/json") });
        }
    }
}
