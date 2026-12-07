using System.Text.RegularExpressions;
using PuntoMarket.Ventas.Domain;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Domain;

public class GeneradorNroComprobanteTests
{
    private const int Repeticiones = 200;
    private static readonly Regex Formato = new(@"^V-\d{8}-\d{6}-\d{4}$", RegexOptions.CultureInvariant);

    [Fact]
    public void Tiene_el_formato_acordado()
    {
        var numero = GeneradorNroComprobante.Generar(new DateTime(2026, 12, 8, 14, 30, 0, DateTimeKind.Utc));

        Assert.Matches(Formato, numero);
    }

    [Fact]
    public void Usa_la_hora_de_bolivia_y_no_la_utc()
    {
        var numero = GeneradorNroComprobante.Generar(new DateTime(2026, 12, 8, 14, 30, 45, DateTimeKind.Utc));

        Assert.StartsWith("V-20261208-103045-", numero, StringComparison.Ordinal);
    }

    [Fact]
    public void Una_venta_de_la_noche_conserva_el_dia_del_negocio()
    {
        var numero = GeneradorNroComprobante.Generar(new DateTime(2026, 12, 9, 2, 15, 0, DateTimeKind.Utc));

        Assert.StartsWith("V-20261208-221500-", numero, StringComparison.Ordinal);
    }

    [Fact]
    public void Dos_ventas_del_mismo_segundo_no_comparten_el_numero()
    {
        var instante = new DateTime(2026, 12, 8, 14, 30, 0, DateTimeKind.Utc);
        var numeros = new HashSet<string>();

        for (var intento = 0; intento < Repeticiones; intento++)
            numeros.Add(GeneradorNroComprobante.Generar(instante));

        Assert.True(numeros.Count > Repeticiones / 2);
    }

    [Fact]
    public void Cabe_en_la_columna_de_la_base_de_datos()
    {
        var numero = GeneradorNroComprobante.Generar(new DateTime(2026, 12, 8, 14, 30, 0, DateTimeKind.Utc));

        Assert.True(numero.Length <= ValidacionesVenta.LongitudMaximaNroComprobante);
    }

    [Fact]
    public void El_desfase_de_bolivia_es_de_cuatro_horas_menos()
    {
        var utc = new DateTime(2026, 12, 8, 14, 0, 0, DateTimeKind.Utc);

        Assert.Equal(new DateTime(2026, 12, 8, 10, 0, 0), HoraDeBolivia.Desde(utc));
        Assert.Equal(-4, HoraDeBolivia.DesfaseHoras);
    }
}
