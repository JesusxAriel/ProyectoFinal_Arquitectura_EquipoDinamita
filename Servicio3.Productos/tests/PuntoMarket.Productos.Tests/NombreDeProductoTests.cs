using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Tests;

public sealed class NombreDeProductoTests
{
    [Theory]
    [InlineData("....")]
    [InlineData("---")]
    [InlineData("###")]
    [InlineData("😀🛒")]
    [InlineData("\u200B\u200B")]
    [InlineData("\u3164")]
    public void RechazaUnNombreSinLetrasNiDigitos(string nombre)
    {
        var resultado = ProductoReglas.Validar(ReglasYCasesTests.Datos with { Nombre = nombre });

        Assert.Equal("Producto.NombreInvalido", resultado.Error.Code);
        Assert.Equal("El nombre debe contener al menos una letra o un dígito.", resultado.Error.Message);
    }

    [Theory]
    [InlineData("Arroz 1 kg")]
    [InlineData("Ñandú")]
    [InlineData("7")]
    [InlineData("Café 😀")]
    public void AceptaUnNombreConAlMenosUnaLetraOUnDigito(string nombre) =>
        Assert.True(ProductoReglas.Validar(ReglasYCasesTests.Datos with { Nombre = nombre }).IsSuccess);

    [Fact]
    public void ElMensajeDeCaracteresDeControlEstaCompleto()
    {
        var resultado = ProductoReglas.Validar(ReglasYCasesTests.Datos with { Nombre = "Arroz\t1" });

        Assert.Equal("El nombre es obligatorio, admite hasta 150 caracteres sin caracteres de control ni HTML.", resultado.Error.Message);
    }
}
