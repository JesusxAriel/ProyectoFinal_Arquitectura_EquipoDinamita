using PuntoMarket.Ventas.Domain;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Domain;

public class ValidacionesVentaTests
{
    private const string Campo = "La descripción del producto";

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    [InlineData("  Arroz   1 kg  ", "Arroz 1 kg")]
    [InlineData("Arroz\t\t1 kg", "Arroz 1 kg")]
    public void Normalizar_recorta_y_colapsa_los_espacios(string? valor, string esperado)
    {
        Assert.Equal(esperado, ValidacionesVenta.Normalizar(valor));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoVacio_rechaza_los_textos_sin_contenido(string? valor)
    {
        var resultado = ValidacionesVenta.NoVacio(valor, Campo);

        Assert.True(resultado.IsFail);
        Assert.Equal("La descripción del producto es obligatoria.", resultado.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoVacio_rechaza_razon_social_sin_contenido(string? valor)
    {
        var resultado = ValidacionesVenta.NoVacio(valor, "La razón social del cliente");

        Assert.True(resultado.IsFail);
        Assert.Equal("La razón social del cliente es obligatoria.", resultado.Error);
    }

    [Fact]
    public void NoVacio_conserva_el_masculino_para_campos_masculinos()
    {
        var resultado = ValidacionesVenta.NoVacio(null, "El cliente");

        Assert.True(resultado.IsFail);
        Assert.Equal("El cliente es obligatorio.", resultado.Error);
    }

    [Fact]
    public void LongitudMaxima_mide_el_texto_ya_normalizado()
    {
        Assert.True(ValidacionesVenta.LongitudMaxima("  ab  ", 2, Campo).IsOk);
        Assert.True(ValidacionesVenta.LongitudMaxima("abc", 2, Campo).IsFail);
    }

    [Fact]
    public void Texto_rechaza_caracteres_de_control()
    {
        Assert.True(ValidacionesVenta.Texto("Arroz\n1 kg", ValidacionesVenta.LongitudMaximaDescripcion, Campo).IsFail);
    }

    [Fact]
    public void Texto_rechaza_un_valor_mas_largo_que_la_columna()
    {
        var largo = new string('a', ValidacionesVenta.LongitudMaximaDescripcion + 1);

        Assert.True(ValidacionesVenta.Texto(largo, ValidacionesVenta.LongitudMaximaDescripcion, Campo).IsFail);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void MayorACero_rechaza_los_valores_no_positivos(int valor)
    {
        var resultado = ValidacionesVenta.MayorACero(valor, "La cantidad");

        Assert.True(resultado.IsFail);
        Assert.Equal("La cantidad debe ser mayor que cero.", resultado.Error);
    }

    [Fact]
    public void NoNegativo_acepta_el_cero_y_rechaza_lo_negativo()
    {
        Assert.True(ValidacionesVenta.NoNegativo(decimal.Zero, "El precio unitario").IsOk);
        Assert.True(ValidacionesVenta.NoNegativo(-0.01m, "El precio unitario").IsFail);
    }

    [Fact]
    public void AlMenosUnaLinea_rechaza_una_venta_sin_lineas()
    {
        Assert.Equal(ValidacionesVenta.SinLineas, ValidacionesVenta.AlMenosUnaLinea(null).Error);
        Assert.Equal(ValidacionesVenta.SinLineas, ValidacionesVenta.AlMenosUnaLinea([]).Error);
    }

    [Fact]
    public void SinProductosRepetidos_rechaza_el_mismo_producto_dos_veces()
    {
        IReadOnlyList<NuevaLineaVenta> lineas =
        [
            new(3, "Arroz 1 kg", 2, 9.50m),
            new(7, "Azúcar 1 kg", 1, 7.00m),
            new(3, "Arroz 1 kg", 1, 9.50m)
        ];

        var resultado = ValidacionesVenta.SinProductosRepetidos(lineas);

        Assert.True(resultado.IsFail);
        Assert.Equal(ValidacionesVenta.ProductoRepetido, resultado.Error);
    }

    [Fact]
    public void SinProductosRepetidos_acepta_productos_distintos()
    {
        IReadOnlyList<NuevaLineaVenta> lineas =
        [
            new(3, "Arroz 1 kg", 2, 9.50m),
            new(7, "Azúcar 1 kg", 1, 7.00m)
        ];

        Assert.True(ValidacionesVenta.SinProductosRepetidos(lineas).IsOk);
    }

    [Fact]
    public void PrimerError_devuelve_el_primer_fallo_y_no_los_siguientes()
    {
        var resultado = ValidacionesVenta.PrimerError(
            Result.Ok(),
            Result.Fail("Primer error."),
            Result.Fail("Segundo error."));

        Assert.Equal("Primer error.", resultado.Error);
    }

    [Fact]
    public void PrimerError_es_correcto_cuando_todo_pasa()
    {
        Assert.True(ValidacionesVenta.PrimerError(Result.Ok(), Result.Ok()).IsOk);
    }
}
