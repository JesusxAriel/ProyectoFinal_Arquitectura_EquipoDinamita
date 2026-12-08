using PuntoMarket.Reportes.Application.Comprobantes;
using Xunit;

namespace PuntoMarket.Reportes.Tests.Comprobantes;

public class MontoEnLetrasTests
{
    private static decimal Monto(string texto) =>
        decimal.Parse(texto, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("0", "Son cero 00/100 bolivianos")]
    [InlineData("1", "Son un 00/100 bolivianos")]
    [InlineData("2", "Son dos 00/100 bolivianos")]
    [InlineData("10", "Son diez 00/100 bolivianos")]
    [InlineData("15", "Son quince 00/100 bolivianos")]
    [InlineData("16", "Son dieciséis 00/100 bolivianos")]
    [InlineData("20", "Son veinte 00/100 bolivianos")]
    [InlineData("21", "Son veintiún 00/100 bolivianos")]
    [InlineData("22", "Son veintidós 00/100 bolivianos")]
    [InlineData("23", "Son veintitrés 00/100 bolivianos")]
    [InlineData("26", "Son veintiséis 00/100 bolivianos")]
    [InlineData("30", "Son treinta 00/100 bolivianos")]
    [InlineData("31", "Son treinta y un 00/100 bolivianos")]
    [InlineData("45", "Son cuarenta y cinco 00/100 bolivianos")]
    [InlineData("99", "Son noventa y nueve 00/100 bolivianos")]
    public void Escribe_los_numeros_menores_a_cien(string monto, string esperado)
    {
        Assert.Equal(esperado, MontoEnLetras.Convertir(Monto(monto)));
    }

    [Theory]
    [InlineData("100", "Son cien 00/100 bolivianos")]
    [InlineData("101", "Son ciento un 00/100 bolivianos")]
    [InlineData("115", "Son ciento quince 00/100 bolivianos")]
    [InlineData("200", "Son doscientos 00/100 bolivianos")]
    [InlineData("500", "Son quinientos 00/100 bolivianos")]
    [InlineData("999", "Son novecientos noventa y nueve 00/100 bolivianos")]
    public void Escribe_los_cientos(string monto, string esperado)
    {
        Assert.Equal(esperado, MontoEnLetras.Convertir(Monto(monto)));
    }

    [Theory]
    [InlineData("1000", "Son mil 00/100 bolivianos")]
    [InlineData("1001", "Son mil un 00/100 bolivianos")]
    [InlineData("2000", "Son dos mil 00/100 bolivianos")]
    [InlineData("21000", "Son veintiún mil 00/100 bolivianos")]
    [InlineData("100000", "Son cien mil 00/100 bolivianos")]
    [InlineData("123456", "Son ciento veintitrés mil cuatrocientos cincuenta y seis 00/100 bolivianos")]
    public void Escribe_los_miles(string monto, string esperado)
    {
        Assert.Equal(esperado, MontoEnLetras.Convertir(Monto(monto)));
    }

    [Theory]
    [InlineData("1000000", "Son un millón 00/100 bolivianos")]
    [InlineData("1000001", "Son un millón un 00/100 bolivianos")]
    [InlineData("2000000", "Son dos millones 00/100 bolivianos")]
    [InlineData("12345678", "Son doce millones trescientos cuarenta y cinco mil seiscientos setenta y ocho 00/100 bolivianos")]
    [InlineData("99999999.99", "Son noventa y nueve millones novecientos noventa y nueve mil novecientos noventa y nueve 99/100 bolivianos")]
    public void Escribe_los_millones(string monto, string esperado)
    {
        Assert.Equal(esperado, MontoEnLetras.Convertir(Monto(monto)));
    }

    [Theory]
    [InlineData("31.5", "Son treinta y un 50/100 bolivianos")]
    [InlineData("0.05", "Son cero 05/100 bolivianos")]
    [InlineData("0.99", "Son cero 99/100 bolivianos")]
    [InlineData("1250.75", "Son mil doscientos cincuenta 75/100 bolivianos")]
    public void Escribe_los_centavos_en_dos_cifras_sobre_cien(string monto, string esperado)
    {
        Assert.Equal(esperado, MontoEnLetras.Convertir(Monto(monto)));
    }

    [Theory]
    [InlineData("10.994", "Son diez 99/100 bolivianos")]
    [InlineData("10.995", "Son once 00/100 bolivianos")]
    [InlineData("0.999", "Son un 00/100 bolivianos")]
    public void Redondea_a_dos_decimales(string monto, string esperado)
    {
        Assert.Equal(esperado, MontoEnLetras.Convertir(Monto(monto)));
    }

    [Theory]
    [InlineData("-0.01")]
    [InlineData("1000000000")]
    public void Rechaza_montos_fuera_de_rango(string monto)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => MontoEnLetras.Convertir(Monto(monto)));
    }
}
