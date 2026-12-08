using Npgsql;
using PuntoMarket.Productos.Adapters.Out.Persistence;
using Entorno = PuntoMarket.Productos.Tests.PostgresStockCrudTests.Entorno;

namespace PuntoMarket.Productos.Tests;

public sealed class PostgresSeedTests
{
    [PostgresFact]
    public async Task SeedCreaStockCincuentaSoloEnProductosNuevosYSuRepeticionNoReponeVentas()
    {
        await using var e = await Entorno.CrearAsync();
        Assert.Empty((await e.Repo.ListarAsync(new(), default)).Value.Items);
        var existente = await e.Repo.CrearAsync(await e.DatosAsync("DEV-AGUA-1L", 7), "usuario-fixture", default);
        Assert.True(existente.IsSuccess);

        // Proveedor ficticio exclusivo del esquema de prueba; nunca se configura en el host real.
        var opciones = new NpgsqlConnectionStringBuilder(e.Source.ConnectionString) {
            Options = "-c puntomarket.seed_proveedor_id=proveedor-fixture"
        };
        await using var sourceSeed = NpgsqlDataSource.Create(opciones.ConnectionString);
        var inicializador = new ProductosDatabaseInitializer(sourceSeed);
        await inicializador.InicializarAsync(true);
        var lista = (await e.Repo.ListarAsync(new(Busqueda: "DEV-"), default)).Value.Items;
        Assert.Equal(3, lista.Count);
        var arroz = Assert.Single(lista, p => p.Codigo == "DEV-ARROZ-1KG");
        var detergente = Assert.Single(lista, p => p.Codigo == "DEV-DETERGENTE");
        Assert.Equal(50, arroz.Stock);
        Assert.Equal(50, detergente.Stock);
        Assert.Equal("proveedor-fixture", arroz.ProveedorId);
        Assert.Equal("seed-desarrollo", arroz.IdUsuarioCreacion);
        Assert.Equal(existente.Value, (await e.Repo.ObtenerAsync(existente.Value.Id, default)).Value);
        Assert.True((await new PostgresStockRepository(e.Source).DescontarAsync([new(arroz.Id, 3)], default)).IsSuccess);

        await inicializador.InicializarAsync(true);
        await inicializador.InicializarAsync(true);
        Assert.Equal(47, (await e.Repo.ObtenerAsync(arroz.Id, default)).Value.Stock);
        Assert.Equal(existente.Value, (await e.Repo.ObtenerAsync(existente.Value.Id, default)).Value);
        Assert.Equal(3, (await e.Repo.ListarAsync(new(Busqueda: "DEV-"), default)).Value.Total);
        Assert.Equal(50, (await e.Repo.ObtenerAsync(detergente.Id, default)).Value.Stock);
    }
}
