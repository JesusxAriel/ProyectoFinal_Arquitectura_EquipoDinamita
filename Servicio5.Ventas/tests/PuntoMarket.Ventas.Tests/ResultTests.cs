using PuntoMarket.Ventas.Domain;
using Xunit;

namespace PuntoMarket.Ventas.Tests;

public class ResultTests
{
    [Fact]
    public void Ok_es_correcto_y_no_lleva_mensaje_de_error()
    {
        var resultado = Result.Ok();

        Assert.True(resultado.IsOk);
        Assert.Equal("", resultado.Error);
        Assert.Equal(ErrorType.Ninguno, resultado.ErrorType);
    }

    [Fact]
    public void Fail_guarda_el_mensaje_y_no_es_correcto()
    {
        var resultado = Result.Fail("Error de prueba.");

        Assert.True(resultado.IsFail);
        Assert.Equal("Error de prueba.", resultado.Error);
        Assert.Equal(ErrorType.Validacion, resultado.ErrorType);
    }

    [Fact]
    public void Fail_generico_sin_tipo_conserva_la_firma_y_usa_validacion()
    {
        Func<string, Result<int>> crear = Result<int>.Fail;
        var resultado = crear("Dato inválido.");

        Assert.True(resultado.IsFail);
        Assert.Equal("Dato inválido.", resultado.Error);
        Assert.Equal(ErrorType.Validacion, resultado.ErrorType);
        Assert.Equal(0, resultado.Value);
    }

    [Theory]
    [InlineData(ErrorType.NoEncontrado)]
    [InlineData(ErrorType.Conflicto)]
    [InlineData(ErrorType.Validacion)]
    [InlineData(ErrorType.NoDisponible)]
    public void Fail_conserva_el_tipo_y_el_mensaje_en_ambos_resultados(ErrorType tipo)
    {
        Result[] resultados = [Result.Fail("Mensaje de negocio.", tipo), Result<int>.Fail("Mensaje de negocio.", tipo)];
        foreach (var resultado in resultados)
        {
            Assert.True(resultado.IsFail);
            Assert.False(resultado.IsOk);
            Assert.Equal(tipo, resultado.ErrorType);
            Assert.Equal("Mensaje de negocio.", resultado.Error);
        }
    }

    [Fact]
    public void Ok_generico_conserva_el_valor_y_no_tiene_tipo_de_error()
    {
        var resultado = Result<int>.Ok(42);
        Assert.True(resultado.IsOk);
        Assert.Equal(42, resultado.Value);
        Assert.Equal("", resultado.Error);
        Assert.Equal(ErrorType.Ninguno, resultado.ErrorType);
    }

    [Fact]
    public void Constructor_protegido_existente_sigue_disponible()
    {
        Assert.Equal(ErrorType.Validacion, new ResultadoDerivado(false, "Error.").ErrorType);
        Assert.Equal(ErrorType.Ninguno, new ResultadoDerivado(true, "").ErrorType);
    }

    private sealed class ResultadoDerivado(bool ok, string error) : Result(ok, error);
}
