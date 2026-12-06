using PuntoMarket.Reportes.Domain;
using Xunit;

namespace PuntoMarket.Reportes.Tests;

public class ResultTests
{
    [Fact]
    public void Ok_es_correcto_y_no_lleva_mensaje_de_error()
    {
        var resultado = Result.Ok();

        Assert.True(resultado.IsOk);
        Assert.Equal("", resultado.Error);
    }

    [Fact]
    public void Fail_guarda_el_mensaje_y_no_es_correcto()
    {
        var resultado = Result.Fail("Error de prueba.");

        Assert.True(resultado.IsFail);
        Assert.Equal("Error de prueba.", resultado.Error);
    }
}
