using System.ComponentModel.DataAnnotations;
using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Tests.Catalogos;

public class TelefonoClienteTests
{
    [Theory]
    [InlineData("44123456", false)]
    [InlineData("61234567", true)]
    [InlineData("71234567", true)]
    public void ElFormularioSoloAceptaCelularesQueEmpiecenCon6O7(string telefono, bool valido)
    {
        var form = new ClienteFormVm { NitCi = "12345", RazonSocial = "Ana", Telefono = telefono };

        var errores = form.Validate(new ValidationContext(form)).ToList();

        Assert.Equal(valido, errores.Count == 0);
        if (!valido)
            Assert.Equal("El teléfono debe tener 8 dígitos y comenzar con 6 o 7.", Assert.Single(errores).ErrorMessage);
    }
}
