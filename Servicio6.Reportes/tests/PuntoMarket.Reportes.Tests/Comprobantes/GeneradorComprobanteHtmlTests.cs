using Microsoft.Extensions.Options;
using PuntoMarket.Reportes.Application.Comprobantes;
using PuntoMarket.Reportes.Infrastructure.Comprobantes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Comprobantes;

public class GeneradorComprobanteHtmlTests
{
    private static readonly DateTime Momento = new(2026, 12, 8, 6, 30, 15);

    private static ComprobanteDto Dto(bool anulada = false, string? motivo = null, decimal descuento = 0m,
        string razonSocial = "Juan Pérez", params LineaComprobanteDto[] lineas)
    {
        lineas = lineas.Length > 0 ? lineas : [new LineaComprobanteDto(2, "Arroz 1 kg", 9.50m, 19.00m)];
        var subtotal = lineas.Sum(l => l.Importe);
        var total = subtotal - descuento;
        return new ComprobanteDto(12, "V-20261208-0012", Momento, "1234567", razonSocial, anulada, motivo, lineas,
            subtotal, descuento, total, MontoEnLetras.Convertir(total), "jperez");
    }

    private static string Html(ComprobanteDto dto, string? logo = null) =>
        new GeneradorComprobanteHtml(Options.Create(new ComprobanteHtmlOpciones { LogoUrl = logo })).GenerarHtml(dto);

    [Fact]
    public void Comprobante_normal_trae_los_datos_con_ortografia_correcta_y_sin_marca_de_anulado()
    {
        var html = Html(Dto());

        Assert.Contains("<html lang=\"es\">", html);
        Assert.Contains("COMPROBANTE DE VENTA", html);
        Assert.Contains("Número de comprobante", html);
        Assert.Contains("V-20261208-0012", html);
        Assert.Contains("Fecha: 08/12/2026", html);
        Assert.Contains("NIT/CI", html);
        Assert.Contains("1234567", html);
        Assert.Contains("Razón social", html);
        Assert.Contains("Juan Pérez", html);
        Assert.Contains("Artículo", html);
        Assert.Contains("Arroz 1 kg", html);
        Assert.Contains("Total Bs", html);
        Assert.Contains("Son Diecinueve 00/100 Bolivianos", html);
        Assert.Contains("Atendido por jperez el 08/12/2026 06:30:15", html);
        Assert.Contains("Gracias por su compra", html);
        Assert.Contains("Imprimir comprobante", html);
        Assert.DoesNotContain("ANULADA", html);
        Assert.DoesNotContain("Subtotal Bs", html);
    }

    [Fact]
    public void Comprobante_anulado_muestra_la_marca_ANULADA_y_el_motivo()
    {
        var html = Html(Dto(anulada: true, motivo: "Error de digitación"));

        Assert.Contains("class=\"sello\"", html);
        Assert.Contains("role=\"alert\">ANULADA</p>", html);
        Assert.Contains("Motivo de la anulación: Error de digitación", html);
    }

    [Fact]
    public void Comprobante_anulado_sin_motivo_conserva_la_marca()
    {
        var html = Html(Dto(anulada: true, motivo: null));

        Assert.Contains("ANULADA", html);
        Assert.DoesNotContain("Motivo de la anulación", html);
    }

    [Fact]
    public void Comprobante_con_descuento_muestra_subtotal_descuento_y_total()
    {
        var html = Html(Dto(descuento: 0.95m));

        Assert.Contains("Subtotal Bs:", html);
        Assert.Contains("19,00", html);
        Assert.Contains("Descuento Bs:", html);
        Assert.Contains("0,95", html);
        Assert.Contains("18,05", html);
        Assert.Contains("Son Dieciocho 05/100 Bolivianos", html);
    }

    [Fact]
    public void Escapa_el_texto_que_viene_de_los_datos()
    {
        var html = Html(Dto(razonSocial: "<script>alert(1)</script>", motivo: "<b>x</b>", anulada: true));

        Assert.DoesNotContain("<script>alert(1)</script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("&lt;b&gt;x&lt;/b&gt;", html);
    }

    [Fact]
    public void Completa_la_tabla_con_filas_vacias_hasta_el_minimo()
    {
        var html = Html(Dto());

        Assert.Equal(9, html.Split("class=\"vacia\"").Length - 1);
    }

    [Fact]
    public void El_logo_solo_aparece_si_se_configura_una_direccion()
    {
        Assert.DoesNotContain("<img", Html(Dto()));
        Assert.Contains("src=\"http://localhost:5100/images/logo.jpg\"", Html(Dto(), "http://localhost:5100/images/logo.jpg"));
    }

    [Fact]
    public void Sin_total_en_letras_no_deja_un_recuadro_vacio()
    {
        var dto = Dto() with { TotalEnLetras = string.Empty };

        Assert.DoesNotContain("class=\"letras\"", Html(dto));
    }

    [Fact]
    public void Es_un_documento_imprimible_con_regla_de_impresion()
    {
        var html = Html(Dto());

        Assert.StartsWith("<!DOCTYPE html>", html);
        Assert.Contains("@media print", html);
        Assert.Contains("window.print()", html);
    }
}
