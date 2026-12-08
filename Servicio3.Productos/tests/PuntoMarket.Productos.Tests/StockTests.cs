using System.Text.Json;
using PuntoMarket.Productos.Application;
using PuntoMarket.Productos.Application.UseCases;
using PuntoMarket.Productos.Domain;

namespace PuntoMarket.Productos.Tests;

public sealed class StockTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(int.MaxValue)]
    public void StockEnteroNoNegativoEsValido(int stock)
    {
        Assert.True(ProductoReglas.Validar(ReglasYCasesTests.Datos with { Stock = stock }).IsSuccess);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(int.MinValue)]
    public void StockNegativoDevuelveResultConErrorDeCampo(int stock)
    {
        var resultado = ProductoReglas.Validar(ReglasYCasesTests.Datos with { Stock = stock });
        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.Error.Type);
        Assert.Equal("Producto.StockInvalido", resultado.Error.Code);
        Assert.Equal("El stock debe ser un entero mayor o igual a cero.", Assert.Single(resultado.Error.Fields!["stock"]));
    }

    [Fact]
    public void ConstructoresAnterioresConservanCompatibilidad()
    {
        Assert.Null(ReglasYCasesTests.Datos.Stock);
        var producto = new Producto(1, "SKU-1", "Producto", 10, 15, 1, 1, "externo", true,
            "creador", null, DateTime.UtcNow, null);
        Assert.Equal(0, producto.Stock);
    }

    [Fact]
    public void NormalizarTextosConservaStockYReglasComerciales()
    {
        var datos = (ReglasYCasesTests.Datos with { Codigo = " sku-1 ", Nombre = " Producto ",
            ProveedorId = " proveedor ", MotivoCambioPrecio = " Ajuste ", Stock = 50 }).Normalizar();
        Assert.Equal("SKU-1", datos.Codigo);
        Assert.Equal("Producto", datos.Nombre);
        Assert.Equal("proveedor", datos.ProveedorId);
        Assert.Equal("Ajuste", datos.MotivoCambioPrecio);
        Assert.Equal(50, datos.Stock);
        Assert.True(ProductoReglas.Validar(datos).IsSuccess);
        Assert.Equal("Producto.CostoInvalido", ProductoReglas.Validar(datos with { Costo = 0 }).Error.Code);
        Assert.Equal("Producto.PrecioVentaInvalido", ProductoReglas.Validar(datos with { PrecioVenta = 9 }).Error.Code);
        Assert.Equal("Producto.MotivoCambioPrecioInvalido",
            ProductoReglas.Validar(datos with { MotivoCambioPrecio = null }, 14).Error.Code);
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(0, 0)]
    [InlineData(50, 50)]
    public async Task AltaDelegaStockInicialYAuditoria(int? solicitado, int esperado)
    {
        var repo = new ReglasYCasesTests.Repo();
        var proveedores = new ReglasYCasesTests.Proveedor();
        var usuario = new ReglasYCasesTests.Usuario { UserId = "administrador-prueba" };
        var resultado = await new CrearProducto(repo, proveedores, usuario)
            .EjecutarAsync(ReglasYCasesTests.Datos with { Stock = solicitado }, default);
        Assert.True(resultado.IsSuccess);
        Assert.Equal(esperado, resultado.Value.Stock);
        Assert.Equal(esperado, repo.DatosGuardados!.Stock);
        Assert.Equal("administrador-prueba", repo.Actor);
        Assert.Equal(1, repo.Escrituras);
        Assert.Equal(1, proveedores.Llamadas);
    }

    [Fact]
    public async Task StockNegativoEnAltaNoInvocaProveedorNiPersistencia()
    {
        var repo = new ReglasYCasesTests.Repo();
        var proveedores = new ReglasYCasesTests.Proveedor();
        var resultado = await new CrearProducto(repo, proveedores, new ReglasYCasesTests.Usuario())
            .EjecutarAsync(ReglasYCasesTests.Datos with { Stock = -1 }, default);
        Assert.Equal("Producto.StockInvalido", resultado.Error.Code);
        Assert.Equal(0, proveedores.Llamadas);
        Assert.Equal(0, repo.Escrituras);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(50)]
    public async Task EdicionComercialConservaStockOmitidoOIgual(int? stock)
    {
        var repo = new ReglasYCasesTests.Repo { Stock = 50 };
        var resultado = await new ActualizarProducto(repo, new ReglasYCasesTests.Proveedor(), new ReglasYCasesTests.Usuario())
            .EjecutarAsync(1, ReglasYCasesTests.Datos with { Nombre = "Nombre editado", Stock = stock }, default);
        Assert.True(resultado.IsSuccess);
        Assert.Equal(50, resultado.Value.Stock);
        Assert.Equal(stock, repo.DatosGuardados!.Stock);
        Assert.Equal("Nombre editado", repo.DatosGuardados.Nombre);
        Assert.Equal(1, repo.Escrituras);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(40)]
    [InlineData(60)]
    public async Task EdicionConStockDistintoRechazaAntesDeHttpYEscritura(int stock)
    {
        var repo = new ReglasYCasesTests.Repo { Stock = 50 };
        var proveedores = new ReglasYCasesTests.Proveedor();
        var resultado = await new ActualizarProducto(repo, proveedores, new ReglasYCasesTests.Usuario())
            .EjecutarAsync(1, ReglasYCasesTests.Datos with { Stock = stock }, default);
        Assert.Equal(ErrorType.Conflict, resultado.Error.Type);
        Assert.Equal("Producto.StockDesactualizado", resultado.Error.Code);
        Assert.Equal(50, repo.Stock);
        Assert.Equal(0, proveedores.Llamadas);
        Assert.Equal(0, repo.Escrituras);
    }

    [Fact]
    public async Task ConsultaIndividualYListadoExponenStock()
    {
        var repo = new ReglasYCasesTests.Repo { Stock = 50 };
        var obtenido = await new ObtenerProducto(repo).EjecutarAsync(1, default);
        var listado = await new ListarProductos(repo).EjecutarAsync(new ListarProductosQuery(), default);
        Assert.Equal(50, obtenido.Value.Stock);
        Assert.Equal(50, Assert.Single(listado.Value.Items).Stock);
        using var json = JsonDocument.Parse(JsonSerializer.Serialize(obtenido.Value, new JsonSerializerOptions(JsonSerializerDefaults.Web)));
        Assert.Equal(50, json.RootElement.GetProperty("stock").GetInt32());
    }
}
