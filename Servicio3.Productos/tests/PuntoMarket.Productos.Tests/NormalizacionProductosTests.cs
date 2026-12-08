using PuntoMarket.Productos.Application;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Tests;

public sealed class NormalizacionProductosTests
{
    [Theory]
    [InlineData(" sku-1 ", "SKU-1")]
    [InlineData("abc._-9", "ABC._-9")]
    [InlineData("\t sku-1 \r\n", "SKU-1")]
    public void CodigoSeRecortaYNormalizaSinCambiarSuReglaAscii(string entrada, string esperado)
    {
        var d = ReglasYCasesTests.Datos with { Codigo = entrada };
        Assert.Equal(esperado, d.Normalizar().Codigo);
        Assert.True(ProductoReglas.Validar(d).IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("SKU 1")]
    [InlineData("SKU\t1")]
    [InlineData("SKU\n1")]
    [InlineData("ÁRBOL")]
    [InlineData("SKU/1")]
    [InlineData("SKU😀")]
    [InlineData("<script>")]
    public void CodigosFueraDeLaReglaDevuelvenResult(string codigo) =>
        Assert.Equal("Producto.CodigoInvalido", ProductoReglas.Validar(ReglasYCasesTests.Datos with { Codigo = codigo }).Error.Code);

    [Theory]
    [InlineData("  Café  con  piña y ñandú  ", "Café con piña y ñandú")]
    [InlineData("  Arroz   1 kg  ", "Arroz 1 kg")]
    [InlineData("\tProducto\r\n", "Producto")]
    [InlineData("Café & té + 50% 😀", "Café & té + 50% 😀")]
    public void NombreNormalizaEspaciosYConservaTildesYSimbolos(string entrada, string esperado)
    {
        var d = ReglasYCasesTests.Datos with { Nombre = entrada };
        Assert.Equal(esperado, d.Normalizar().Nombre);
        Assert.Equal(d.Normalizar(), d.Normalizar().Normalizar());
        Assert.True(ProductoReglas.Validar(d).IsSuccess);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t\r\n ")]
    [InlineData("Pro\tducto")]
    [InlineData("Pro\nducto")]
    [InlineData("Pro\u0000ducto")]
    [InlineData("Arroz  \t  1 kg")]
    [InlineData("Arroz  \n  1 kg")]
    [InlineData("Arroz  \u0000  1 kg")]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("Producto <img src=x onerror=alert(1)>")]
    public void NombreVacioControlesInterioresOEtiquetasSonInvalidos(string nombre) =>
        Assert.Equal("Producto.NombreInvalido", ProductoReglas.Validar(ReglasYCasesTests.Datos with { Nombre = nombre }).Error.Code);

    [Theory]
    [InlineData(50, 150, true)]
    [InlineData(51, 150, false)]
    [InlineData(50, 151, false)]
    public void LongitudSeValidaDespuesDeNormalizar(int codigo, int nombre, bool valido)
    {
        var d = ReglasYCasesTests.Datos with { Codigo = "  " + new string('a', codigo) + "  ", Nombre = "  " + new string('ñ', nombre) + "  " };
        Assert.Equal(valido, ProductoReglas.Validar(d).IsSuccess);
    }

    [Fact]
    public void NombreMideLongitudReducidaSinNormalizarOtrosCampos()
    {
        var d = ReglasYCasesTests.Datos with { Nombre = new string('ñ', 148) + "   X",
            ProveedorId = "  proveedor  externo  ", MotivoCambioPrecio = "  Motivo  comercial  " };
        Assert.Equal(150, d.Normalizar().Nombre!.Length);
        Assert.True(ProductoReglas.Validar(d).IsSuccess);
        Assert.Equal("proveedor  externo", d.Normalizar().ProveedorId);
        Assert.Equal("Motivo  comercial", d.Normalizar().MotivoCambioPrecio);
        Assert.True(ProductoReglas.Validar(d with { Nombre = new string('ñ', 149) + "   X" }).IsFailure);
    }

    [Fact]
    public void BusquedaMideElTextoRecortadoYConservaParametrosPublicos()
    {
        var q = new ListarProductosQuery("  " + new string('ñ', 150) + "  ", "Activos", "Nombre", false, 2, 25);
        var r = q.Normalizar();
        Assert.True(r.IsSuccess);
        Assert.Equal(new string('ñ', 150), r.Value.Busqueda);
        Assert.Equal(q with { Busqueda = new string('ñ', 150) }, r.Value);
        Assert.Equal("", new ListarProductosQuery(new string(' ', 151)).Normalizar().Value.Busqueda);
        Assert.True(new ListarProductosQuery(new string('a', 151)).Normalizar().IsFailure);
    }

    [Theory]
    [InlineData("\tproducto")]
    [InlineData("producto\n")]
    [InlineData("pro\u0000ducto")]
    public void BusquedaMantieneElRechazoDeControlesInclusoEnLosExtremos(string busqueda) =>
        Assert.Equal("Producto.ConsultaInvalida", new ListarProductosQuery(busqueda).Normalizar().Error.Code);
}
