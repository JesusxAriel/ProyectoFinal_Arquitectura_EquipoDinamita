using PuntoMarket.Ventas.Domain;
using PuntoMarket.Ventas.Domain.Descuentos;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Domain;

public class DescuentosTests
{
    [Theory]
    [InlineData(0, 0)]
    [InlineData(199.99, 0)]
    [InlineData(200.00, 6.00)]
    [InlineData(250.00, 7.50)]
    [InlineData(499.99, 15.00)]
    [InlineData(500.00, 25.00)]
    [InlineData(600.00, 30.00)]
    public void El_descuento_depende_del_tramo_del_subtotal(decimal subtotal, decimal esperado)
    {
        var calculadora = new CalculadoraDeDescuento(SelectorDeEstrategia.Para(subtotal));

        Assert.Equal(esperado, calculadora.Calcular(subtotal));
    }

    [Theory]
    [InlineData(199.99, typeof(SinDescuento))]
    [InlineData(200.00, typeof(DescuentoBasico))]
    [InlineData(499.99, typeof(DescuentoBasico))]
    [InlineData(500.00, typeof(DescuentoPreferencial))]
    public void El_selector_devuelve_la_estrategia_de_cada_tramo(decimal subtotal, Type esperada)
    {
        Assert.IsType(esperada, SelectorDeEstrategia.Para(subtotal));
    }

    [Theory]
    [InlineData(200.50, 6.02)]  // 6,015
    [InlineData(201.50, 6.05)]  // 6,045
    public void El_descuento_basico_redondea_el_medio_centavo_hacia_arriba(decimal subtotal, decimal esperado)
    {
        Assert.Equal(esperado, new DescuentoBasico().CalcularDescuento(subtotal));
    }

    [Theory]
    [InlineData(500.10, 25.01)]  // 25,005
    [InlineData(500.50, 25.03)]  // 25,025
    public void El_descuento_preferencial_redondea_el_medio_centavo_hacia_arriba(decimal subtotal, decimal esperado)
    {
        Assert.Equal(esperado, new DescuentoPreferencial().CalcularDescuento(subtotal));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-10)]
    public void Un_subtotal_sin_importe_no_genera_descuento(decimal subtotal)
    {
        Assert.Equal(decimal.Zero, new DescuentoBasico().CalcularDescuento(subtotal));
        Assert.Equal(decimal.Zero, new DescuentoPreferencial().CalcularDescuento(subtotal));
    }

    [Fact]
    public void El_subtotal_para_elegir_la_estrategia_es_el_de_la_venta()
    {
        NuevaLineaVenta[] lineas = [new(1, "Arroz", 3, 33.33m), new(2, "Aceite", 1, 100.01m)];

        Assert.Equal(200.00m, Venta.CalcularSubtotal(lineas));
        Assert.Equal(0m, Venta.CalcularSubtotal(null));
        Assert.Equal(0m, Venta.CalcularSubtotal([new(0, null, -1, -1m)]));
    }

    [Theory]
    [InlineData(150, 0, "Sin descuento (compra menor a Bs. 200)")]
    [InlineData(250, 7.50, "Descuento por compra de Bs. 200 o más (3 %): − Bs. 7,50")]
    [InlineData(600, 30.00, "Descuento por compra de Bs. 500 o más (5 %): − Bs. 30,00")]
    // Ventas guardadas con la regla anterior: se informa lo que se aplicó.
    [InlineData(19.00, 0.95, "Descuento (5 %): − Bs. 0,95")]
    [InlineData(300, 15.00, "Descuento (5 %): − Bs. 15,00")]
    [InlineData(960, 0, "Sin descuento")]
    public void El_texto_se_deduce_del_subtotal_y_el_descuento_guardados(decimal subtotal, decimal descuento, string esperado)
    {
        Assert.Equal(esperado, TextoDeDescuento.DeVenta(subtotal, descuento));
    }

    [Theory]
    [InlineData(100, null)]
    [InlineData(150, "Agregue Bs. 50,00 más para obtener 3 % de descuento")]
    [InlineData(200, null)]
    [InlineData(455, "Agregue Bs. 45,00 más para obtener 5 % de descuento")]
    [InlineData(500, null)]
    public void La_pista_aparece_cuando_falta_poco_para_el_siguiente_tramo(decimal subtotal, string? esperada)
    {
        Assert.Equal(esperada, EstimacionDeDescuento.Para(subtotal).Pista);
    }

    [Fact]
    public void La_estimacion_trae_porcentaje_monto_total_y_etiqueta()
    {
        var estimacion = EstimacionDeDescuento.Para(1250m);

        Assert.Equal(5, estimacion.Porcentaje);
        Assert.Equal(62.50m, estimacion.Monto);
        Assert.Equal(1187.50m, estimacion.Total);
        Assert.Equal("Descuento por compra de Bs. 500 o más (5 %): − Bs. 62,50", estimacion.Etiqueta);
    }
}
