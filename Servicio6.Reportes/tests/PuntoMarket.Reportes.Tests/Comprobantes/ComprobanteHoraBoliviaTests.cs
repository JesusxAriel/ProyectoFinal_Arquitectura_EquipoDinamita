using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PuntoMarket.Reportes.Application.Comprobantes;
using PuntoMarket.Reportes.Infrastructure.Comprobantes;
using PuntoMarket.Reportes.Tests.Fakes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Comprobantes;

/// <summary>De la fecha guardada en UTC al HTML que se imprime.</summary>
public class ComprobanteHoraBoliviaTests
{
    [Fact]
    public async Task Una_venta_de_las_23_30_en_Bolivia_se_imprime_con_su_dia()
    {
        var repositorio = new FakeComprobanteRepository();
        var guardada = new DateTime(2026, 12, 8, 3, 30, 0, DateTimeKind.Utc);
        await repositorio.GuardarAsync(ComprobanteEjemplo.Crear(fecha: guardada), CancellationToken.None);
        var generador = new GeneradorComprobanteHtml(Options.Create(new ComprobanteHtmlOpciones()),
            NullLogger<GeneradorComprobanteHtml>.Instance);

        var html = generador.GenerarHtml((await new ComprobanteService(repositorio).ObtenerAsync(12))!);

        Assert.Contains("Fecha: 07/12/2026", html);
        Assert.Contains("Atendido por jperez el 07/12/2026 23:30:00", html);
    }
}
