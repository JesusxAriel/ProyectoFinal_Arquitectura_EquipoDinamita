using PuntoMarket.Productos.Domain;
using Entorno = PuntoMarket.Productos.Tests.PostgresStockCrudTests.Entorno;

namespace PuntoMarket.Productos.Tests;

public sealed class CodigoAutomaticoTests
{
    [Theory]
    [InlineData("Plátano", "PLA")]
    [InlineData("  ñandú  ", "NAN")]
    [InlineData("Piña Colada", "PCI")]
    [InlineData("Dulce de leche", "DDL")]
    [InlineData("Leche Entera PIL 1L", "LEP")]
    [InlineData("Arroz Grano de Oro", "AGD")]
    [InlineData("Té", "TEX")]
    [InlineData("A", "AXX")]
    [InlineData("7UP", "UPX")]
    [InlineData("3 Estrellas Premium", "EPS")]
    [InlineData("Coca-Cola", "CCO")]
    [InlineData("2 x 1", "XXX")]
    [InlineData("100 % 24/7", "PRD")]
    [InlineData("", "PRD")]
    public void ElPrefijoSonTresLetrasDelNombreSinTildes(string nombre, string esperado) =>
        Assert.Equal(esperado, CodigoProducto.Prefijo(nombre));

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
    public async Task ElNumeroSigueAlMaximoDelPrefijoAunqueSeaDeLaReglaAnterior()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = await e.DatosAsync("LAC-004", 1);
        Assert.True((await e.Repo.CrearAsync(datos, "admin", default)).IsSuccess);
        Assert.True((await e.Repo.CrearAsync(datos with { Codigo = "LAC-ESPECIAL" }, "admin", default)).IsSuccess);
        var nombre = datos with { Codigo = null, Nombre = "Lácteo fresco" };
        Assert.Equal("LFA", CodigoProducto.Prefijo(nombre.Nombre));

        var primero = await e.Repo.CrearAsync(datos with { Codigo = null, Nombre = "Lacteos" }, "admin", default);
        var segundo = await e.Repo.CrearAsync(datos with { Codigo = "", Nombre = "Lactosa" }, "admin", default);
        var otroPrefijo = await e.Repo.CrearAsync(nombre, "admin", default);

        Assert.Equal("LAC-005", primero.Value.Codigo);
        Assert.Equal("LAC-006", segundo.Value.Codigo);
        Assert.Equal("LFA-001", otroPrefijo.Value.Codigo);
    }

    [PostgresFact]
    public async Task PasadosLos999ElNumeroSigueCreciendo()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = await e.DatosAsync("PLA-999", 1);
        Assert.True((await e.Repo.CrearAsync(datos, "admin", default)).IsSuccess);

        var mil = await e.Repo.CrearAsync(datos with { Codigo = null, Nombre = "Plátano" }, "admin", default);
        var siguiente = await e.Repo.CrearAsync(datos with { Codigo = null, Nombre = "Plátano" }, "admin", default);

        Assert.Equal("PLA-1000", mil.Value.Codigo);
        Assert.Equal("PLA-1001", siguiente.Value.Codigo);
    }

    [PostgresFact]
    public async Task LaSugerenciaNoReservaElNumero()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = (await e.DatosAsync("X", 1)) with { Codigo = null, Nombre = "Plátano" };

        Assert.Equal("PLA-001", (await e.Repo.CodigoSugeridoAsync("Plátano", default)).Value);
        Assert.Equal("PLA-001", (await e.Repo.CodigoSugeridoAsync("Plátano", default)).Value);
        Assert.Equal("PLA-001", (await e.Repo.CrearAsync(datos, "admin", default)).Value.Codigo);
        Assert.Equal("PLA-002", (await e.Repo.CodigoSugeridoAsync("Plátano", default)).Value);
    }

    [PostgresFact]
    public async Task LasAltasSimultaneasDelMismoPrefijoNoRepitenCodigo()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = (await e.DatosAsync("X", 1)) with { Codigo = null, Nombre = "Plátano" };

        var altas = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => e.Repo.CrearAsync(datos, "admin", default)));

        Assert.All(altas, alta => Assert.True(alta.IsSuccess, alta.Error.Message));
        Assert.Equal(Enumerable.Range(1, 12).Select(n => CodigoProducto.Formar("PLA", n)),
            altas.Select(alta => alta.Value.Codigo).Order());
    }

    [PostgresFact]
    public async Task AlEditarSeConservaElCodigoGuardado()
    {
        await using var e = await Entorno.CrearAsync();
        var datos = await e.DatosAsync("LAC-001", 1);
        var creado = (await e.Repo.CrearAsync(datos, "admin", default)).Value;

        var editado = await e.Repo.ActualizarAsync(creado.Id,
            datos with { Codigo = "OTRO-999", Stock = null, Nombre = "Plátano" }, "admin", default);

        Assert.True(editado.IsSuccess, editado.Error.Message);
        Assert.Equal("LAC-001", editado.Value.Codigo);
        Assert.Equal("Plátano", editado.Value.Nombre);
    }
}
