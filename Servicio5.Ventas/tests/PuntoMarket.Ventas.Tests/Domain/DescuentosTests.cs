using PuntoMarket.Ventas.Domain.Descuentos;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Domain;

public class DescuentosTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(19.00)]
    [InlineData(1234.56)]
    public void El_cliente_generico_no_recibe_descuento(decimal subtotal)
    {
        Assert.Equal(decimal.Zero, new SinDescuento().CalcularDescuento(subtotal));
    }

    [Theory]
    [InlineData(19.00, 0.95)]
    [InlineData(100.00, 5.00)]
    [InlineData(10.10, 0.51)]
    [InlineData(0.10, 0.01)]
    public void El_descuento_estandar_es_el_cinco_por_ciento_redondeado_a_dos_decimales(
        decimal subtotal, decimal esperado)
    {
        Assert.Equal(esperado, new DescuentoEstandar().CalcularDescuento(subtotal));
    }

    [Fact]
    public void El_descuento_estandar_redondea_alejandose_del_cero()
    {
        Assert.Equal(0.51m, new DescuentoEstandar().CalcularDescuento(10.10m));
        Assert.Equal(0.13m, new DescuentoEstandar().CalcularDescuento(2.50m));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void El_descuento_estandar_no_calcula_sobre_un_subtotal_no_positivo(decimal subtotal)
    {
        Assert.Equal(decimal.Zero, new DescuentoEstandar().CalcularDescuento(subtotal));
    }

    [Fact]
    public void La_calculadora_delega_en_la_estrategia_que_recibe()
    {
        var generico = new CalculadoraDeDescuento(new SinDescuento());
        var registrado = new CalculadoraDeDescuento(new DescuentoEstandar());

        Assert.Equal(decimal.Zero, generico.Calcular(19.00m));
        Assert.Equal(0.95m, registrado.Calcular(19.00m));
    }

    [Fact]
    public void La_calculadora_expone_el_nombre_de_la_estrategia()
    {
        Assert.Equal(SinDescuento.NombreDeLaEstrategia, new CalculadoraDeDescuento(new SinDescuento()).NombreDeLaEstrategia);
        Assert.Equal(DescuentoEstandar.NombreDeLaEstrategia, new CalculadoraDeDescuento(new DescuentoEstandar()).NombreDeLaEstrategia);
    }

    [Fact]
    public void La_calculadora_no_acepta_una_estrategia_nula()
    {
        Assert.Throws<ArgumentNullException>(() => new CalculadoraDeDescuento(null!));
    }

    [Fact]
    public void El_selector_elige_la_estrategia_segun_el_tipo_de_cliente()
    {
        Assert.IsType<SinDescuento>(SelectorDeEstrategia.Para(clienteEsGenerico: true));
        Assert.IsType<DescuentoEstandar>(SelectorDeEstrategia.Para(clienteEsGenerico: false));
    }
}
