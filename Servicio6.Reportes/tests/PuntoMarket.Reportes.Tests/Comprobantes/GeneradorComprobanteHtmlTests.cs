using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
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
            subtotal, descuento, total, MontoEnLetras.Convertir(total), "jperez",
            "mlopez", new DateTime(2026, 12, 9, 14, 5, 0));
    }

    private static string Html(ComprobanteDto dto, string? logo = null) =>
        new GeneradorComprobanteHtml(Options.Create(new ComprobanteHtmlOpciones { LogoUrl = logo }), NullLogger<GeneradorComprobanteHtml>.Instance)
            .GenerarHtml(dto);

    [Fact]
    public void El_pie_indica_cuando_y_quien_genero_el_comprobante()
    {
        Assert.Contains("Generado el 09/12/2026 14:05 (hora de Bolivia) por mlopez", Html(Dto()));
    }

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
        Assert.Contains("Total Bs.", html);
        Assert.Contains("Son diecinueve 00/100 bolivianos", html);
        Assert.Contains("Atendido por jperez el 08/12/2026 06:30:15", html);
        Assert.Contains("Gracias por su compra", html);
        Assert.Contains("Imprimir comprobante", html);
        Assert.DoesNotContain("ANULADA", html);
        Assert.DoesNotContain("Subtotal Bs", html);
        Assert.Contains("Sin descuento", html);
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

        Assert.Contains("Subtotal Bs.:", html);
        Assert.Contains("19,00", html);
        Assert.Contains("Descuento: − Bs. 0,95", System.Net.WebUtility.HtmlDecode(html));
        Assert.Contains("18,05", html);
        Assert.Contains("Son dieciocho 05/100 bolivianos", html);
    }

    [Fact]
    public void Muestra_el_texto_de_descuento_que_define_Ventas()
    {
        const string etiqueta = "Descuento por compra de Bs. 200 o más (3 %): − Bs. 7,50";

        var html = System.Net.WebUtility.HtmlDecode(Html(Dto(descuento: 0.95m) with { EtiquetaDescuento = etiqueta }));

        Assert.Contains(etiqueta, html);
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
    public void El_comprobante_normal_lleva_el_logo_embebido_como_data_URI()
    {
        var html = Html(Dto());

        Assert.Contains("<img class=\"logo\" src=\"data:image/jpeg;base64,", html);
        Assert.Contains("alt=\"Logo PuntoMarket\"", html);
    }

    [Fact]
    public void El_comprobante_anulado_tambien_lleva_el_logo_embebido()
    {
        var html = Html(Dto(anulada: true, motivo: "Error de digitación"));

        Assert.Contains("src=\"data:image/jpeg;base64,", html);
        Assert.Contains("role=\"alert\">ANULADA</p>", html);
    }

    [Fact]
    public void El_logo_embebido_es_un_JPG_liviano_y_no_se_oculta_al_imprimir()
    {
        var html = Html(Dto());
        var inicio = html.IndexOf("data:image/jpeg;base64,", StringComparison.Ordinal) + "data:image/jpeg;base64,".Length;
        var base64 = html[inicio..html.IndexOf('"', inicio)];
        var bytes = Convert.FromBase64String(base64);

        Assert.Equal(new byte[] { 0xFF, 0xD8, 0xFF }, bytes[..3]);
        Assert.InRange(bytes.Length, 1, 30_000);
        var impresion = html[html.IndexOf("@media print", StringComparison.Ordinal)..];
        Assert.DoesNotMatch(@"\.logo\s*\{[^}]*display:\s*none", impresion);
    }

    [Fact]
    public void Cada_comprobante_reutiliza_el_mismo_logo_leido_una_sola_vez()
    {
        var lecturas = 0;
        var generador = new GeneradorComprobanteHtml(Options.Create(new ComprobanteHtmlOpciones()),
            NullLogger<GeneradorComprobanteHtml>.Instance, () => { lecturas++; return [0xFF, 0xD8, 0xFF]; });

        generador.GenerarHtml(Dto());
        generador.GenerarHtml(Dto(anulada: true));

        Assert.Equal(1, lecturas);
    }

    [Fact]
    public void Si_el_recurso_falta_el_comprobante_sale_sin_imagen_y_se_registra_una_advertencia()
    {
        var logger = new RegistroDePrueba();
        var generador = new GeneradorComprobanteHtml(Options.Create(new ComprobanteHtmlOpciones()), logger, () => null);

        var html = generador.GenerarHtml(Dto());

        Assert.DoesNotContain("<img", html);
        Assert.Contains("COMPROBANTE DE VENTA", html);
        Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Warning);
    }

    [Fact]
    public void Si_leer_el_recurso_lanza_una_excepcion_el_comprobante_sale_sin_imagen()
    {
        var logger = new RegistroDePrueba();
        var generador = new GeneradorComprobanteHtml(Options.Create(new ComprobanteHtmlOpciones()), logger,
            () => throw new IOException("recurso dañado"));

        var html = generador.GenerarHtml(Dto());

        Assert.DoesNotContain("<img", html);
        Assert.Contains(logger.Entradas, e => e.Nivel == LogLevel.Warning);
    }

    [Fact]
    public void Una_direccion_configurada_reemplaza_al_logo_embebido()
    {
        var html = Html(Dto(), "http://localhost:5100/images/logo.jpg");

        Assert.Contains("src=\"http://localhost:5100/images/logo.jpg\"", html);
        Assert.DoesNotContain("data:image", html);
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

    private sealed class RegistroDePrueba : ILogger<GeneradorComprobanteHtml>
    {
        public List<(LogLevel Nivel, string Mensaje)> Entradas { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Entradas.Add((logLevel, formatter(state, exception)));
    }
}
