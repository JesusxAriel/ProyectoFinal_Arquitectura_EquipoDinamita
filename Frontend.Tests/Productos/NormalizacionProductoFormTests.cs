using System.ComponentModel.DataAnnotations;
using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Tests.Productos;

public sealed class NormalizacionProductoFormTests
{
    [Theory]
    [InlineData(50, 150, true)]
    [InlineData(51, 150, false)]
    [InlineData(50, 151, false)]
    public void LimitesDelFormularioSeAplicanAlValorSinEspaciosExteriores(int codigo, int nombre, bool valido)
    {
        var form = ProductosApiClientTests.Formulario();
        form.Codigo = "  " + new string('a', codigo) + "  ";
        form.Nombre = "  " + new string('ñ', nombre) + "  ";
        var errores = new List<ValidationResult>();
        Assert.Equal(valido, Validator.TryValidateObject(form, new ValidationContext(form), errores, true));
        Assert.Equal(new string('a', codigo), form.Codigo);
        Assert.Equal(new string('ñ', nombre), form.Nombre);
    }

    [Fact]
    public void TrimeoReduceEspaciosInterioresYConservaTildes()
    {
        var form = ProductosApiClientTests.Formulario();
        form.Nombre = "  Café  con  piña 😀  ";
        Assert.Equal("Café con piña 😀", form.Nombre);
        form.Codigo = "   ";
        var errores = new List<ValidationResult>();
        Assert.False(Validator.TryValidateObject(form, new ValidationContext(form), errores, true));
        Assert.Contains(errores, e => e.MemberNames.Contains(nameof(ProductoFormVm.Codigo)));
    }

    [Fact]
    public void MotivoAplicaElMismoLimiteNormalizadoDelBackend()
    {
        var form = ProductosApiClientTests.Formulario();
        form.MotivoCambioPrecio = "  " + new string('ñ', 250) + "  ";
        var errores = new List<ValidationResult>();
        Assert.True(Validator.TryValidateObject(form, new ValidationContext(form), errores, true));
        Assert.Equal(new string('ñ', 250), form.MotivoCambioPrecio);
        form.MotivoCambioPrecio = new string('ñ', 251);
        Assert.False(Validator.TryValidateObject(form, new ValidationContext(form), errores, true));
    }

    [Theory]
    [InlineData("  Arroz   1 kg  ", "Arroz 1 kg")]
    [InlineData("  Café  y  ñandú 😀 & + 50%  ", "Café y ñandú 😀 & + 50%")]
    [InlineData("Arroz  \t  1 kg", "Arroz \t 1 kg")]
    [InlineData("Arroz  \n  1 kg", "Arroz \n 1 kg")]
    public void NombreNormalizaSoloEspaciosSinOcultarControles(string entrada, string esperado)
    {
        var form = ProductosApiClientTests.Formulario();
        form.Nombre = entrada;
        Assert.Equal(esperado, form.Nombre);
        form.Nombre = form.Nombre;
        Assert.Equal(esperado, form.Nombre);
    }

    [Fact]
    public void LongitudDelNombreSeValidaDespuesDeReducirEspacios()
    {
        var form = ProductosApiClientTests.Formulario();
        form.Nombre = new string('ñ', 148) + "   X";
        form.MotivoCambioPrecio = "  Motivo  comercial  ";
        var errores = new List<ValidationResult>();
        Assert.True(Validator.TryValidateObject(form, new ValidationContext(form), errores, true));
        Assert.Equal(150, form.Nombre!.Length);
        Assert.Equal("Motivo  comercial", form.MotivoCambioPrecio);
        form.Nombre = new string('ñ', 149) + "   X";
        Assert.False(Validator.TryValidateObject(form, new ValidationContext(form), errores, true));
    }
}
