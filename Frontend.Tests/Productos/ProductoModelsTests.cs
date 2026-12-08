using System.ComponentModel.DataAnnotations;
using PuntoMarket.Frontend.Catalogos;

namespace PuntoMarket.Frontend.Tests.Productos;

public sealed class ProductoModelsTests
{
    [Theory]
    [InlineData(null, false)]
    [InlineData(-1, false)]
    [InlineData(int.MinValue, false)]
    [InlineData(0, true)]
    [InlineData(50, true)]
    [InlineData(int.MaxValue, true)]
    public void StockInicialExigeUnEnteroNoNegativo(int? stock, bool valido)
    {
        var form = ProductosApiClientTests.Formulario(stock);
        var errores = new List<ValidationResult>();
        Assert.Equal(valido, Validator.TryValidateObject(form, new ValidationContext(form), errores, true));
        if (!valido)
        {
            var error = Assert.Single(errores);
            Assert.Equal(ProductoFormVm.ErrorStockInicial, error.ErrorMessage);
            Assert.Contains(nameof(ProductoFormVm.StockInicial), error.MemberNames);
        }
    }

    [Fact]
    public void FormularioYConstructorAnteriorConservanCeroComoValorInicial()
    {
        Assert.Equal(0, new ProductoFormVm().StockInicial);
        var producto = new ProductoVm(1, "SKU-1", "Producto", 10, 15, 1, 2, "proveedor",
            true, "admin", null, DateTime.UtcNow, null);
        Assert.Equal(0, producto.Stock);
    }
}
