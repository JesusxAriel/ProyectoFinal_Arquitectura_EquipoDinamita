using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MySqlConnector;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Tests.Comprobantes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Http;

public class GlobalExceptionHandlerTests(ReportesApiFactory fabrica) : IClassFixture<ReportesApiFactory>
{
    [Fact]
    public async Task Si_falla_MySql_responde_503_sin_detalles_internos()
    {
        var (estado, cuerpo, problema) = await Consultar(async ct =>
        {
            await using var conexion = new MySqlConnection("Server=127.0.0.1;Port=1;Connection Timeout=2");
            await conexion.OpenAsync(ct);
        });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, estado);
        Assert.Equal("Persistencia no disponible", problema.Title);
        Assert.Equal("Ocurrió un error inesperado. Intente nuevamente.", problema.Detail);
        Assert.DoesNotContain("127.0.0.1", cuerpo);
    }

    [Fact]
    public async Task Cualquier_otro_error_responde_500_con_un_mensaje_generico()
    {
        var (estado, cuerpo, problema) = await Consultar(_ => throw new InvalidOperationException("dato interno"));

        Assert.Equal(HttpStatusCode.InternalServerError, estado);
        Assert.Equal("Error interno del servidor", problema.Title);
        Assert.DoesNotContain("dato interno", cuerpo);
    }

    private async Task<(HttpStatusCode, string, ProblemDetails)> Consultar(Func<CancellationToken, Task> fallo)
    {
        using var aplicacion = fabrica.WithWebHostBuilder(builder => builder.ConfigureTestServices(servicios =>
        {
            servicios.RemoveAll<IComprobanteRepository>();
            servicios.AddSingleton<IComprobanteRepository>(new RepositorioConFallo(fallo));
        }));
        var cliente = aplicacion.CreateClient();
        cliente.DefaultRequestHeaders.Add("X-Rol", "Cajero");

        var respuesta = await cliente.GetAsync("/api/reportes/comprobantes/12");

        Assert.Equal("application/problem+json", respuesta.Content.Headers.ContentType?.MediaType);
        return (respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(),
            (await respuesta.Content.ReadFromJsonAsync<ProblemDetails>())!);
    }

    private sealed class RepositorioConFallo(Func<CancellationToken, Task> fallo) : IComprobanteRepository
    {
        public Task GuardarAsync(Comprobante comprobante, CancellationToken ct) => fallo(ct);

        public async Task<Comprobante?> ObtenerAsync(int ventaId, CancellationToken ct)
        {
            await fallo(ct);
            return null;
        }

        public Task RegistrarGeneracionAsync(int ventaId, string usuario, DateTime momento, CancellationToken ct) => fallo(ct);

        public async Task<bool> MarcarAnuladoAsync(int ventaId, string motivo, string usuario, DateTime momento, CancellationToken ct)
        {
            await fallo(ct);
            return false;
        }
    }
}
