using PuntoMarket.Productos.Domain;
using Entorno = PuntoMarket.Productos.Tests.PostgresStockCrudTests.Entorno;

namespace PuntoMarket.Productos.Tests;

public sealed class CodigoAutomaticoTests
{
    [Theory]
    [InlineData("Lácteos y Derivados", "LAC")]
    [InlineData("Panadería y Repostería", "PAN")]
    [InlineData("Limpieza del Hogar", "LIM")]
    [InlineData("  ñandú  ", "NAN")]
    [InlineData("2 de 3", "PRO")]
    public void ElPrefijoSonTresLetrasDeLaCategoriaSinTildes(string categoria, string esperado) =>
        Assert.Equal(esperado, CodigoProducto.Prefijo(categoria));

    [Theory]
    [InlineData(1, "LAC-001")]
    [InlineData(42, "LAC-042")]
    [InlineData(1234, "LAC-1234")]
    public void ElNumeroTieneAlMenosTresCifras(long numero, string esperado) =>
        Assert.Equal(esperado, CodigoProducto.Formar("LAC", numero));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void SinCodigoSoloEsValidoCuandoElServidorPuedeCompletarlo(string? codigo)
    {
        var datos = ReglasYCasesTests.Datos with { Codigo = codigo };
        Assert.True(ProductoReglas.Validar(datos, codigoOpcional: true).IsSuccess);
        Assert.Equal("Producto.CodigoInvalido", ProductoReglas.Validar(datos).Error.Code);
    }

    [Fact]
    public void UnCodigoExplicitoSigueDebiendoCumplirLaRegla() => Assert.Equal("Producto.CodigoInvalido",
        ProductoReglas.Validar(ReglasYCasesTests.Datos with { Codigo = "CON ESPACIO" }, codigoOpcional: true).Error.Code);

    [PostgresFact]
    public async Task GeneraCorrelativosSinChocarConLosCodigosExistentes()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = await e.DatosAsync("ALI-001", 1);
        Assert.True((await e.Repo.CrearAsync(datos, "admin", default)).IsSuccess);
        Assert.True((await e.Repo.CrearAsync(datos with { Codigo = "ALI-003" }, "admin", default)).IsSuccess);
        var prefijo = CodigoProducto.Prefijo((await e.Repo.CatalogosAsync(default)).Value.Categorias[0].Nombre);
        Assert.Equal("ALI", prefijo);

        var primero = await e.Repo.CrearAsync(datos with { Codigo = null }, "admin", default);
        var segundo = await e.Repo.CrearAsync(datos with { Codigo = "" }, "admin", default);

        Assert.Equal("ALI-002", primero.Value.Codigo);
        Assert.Equal("ALI-004", segundo.Value.Codigo);
    }

    [PostgresFact]
    public async Task LasAltasSimultaneasRecibenCodigosDistintos()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = (await e.DatosAsync("X", 1)) with { Codigo = null };

        var altas = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => e.Repo.CrearAsync(datos, "admin", default)));

        Assert.All(altas, alta => Assert.True(alta.IsSuccess, alta.Error.Message));
        Assert.Equal(12, altas.Select(alta => alta.Value.Codigo).Distinct().Count());
    }

    [PostgresFact]
    public async Task AlEditarSeConservaElCodigoGuardado()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = await e.DatosAsync("LAC-001", 1);
        var creado = (await e.Repo.CrearAsync(datos, "admin", default)).Value;

        var editado = await e.Repo.ActualizarAsync(creado.Id,
            datos with { Codigo = "OTRO-999", Stock = null, Nombre = "Nombre nuevo" }, "admin", default);

        Assert.True(editado.IsSuccess, editado.Error.Message);
        Assert.Equal("LAC-001", editado.Value.Codigo);
        Assert.Equal("Nombre nuevo", editado.Value.Nombre);
    }
}
