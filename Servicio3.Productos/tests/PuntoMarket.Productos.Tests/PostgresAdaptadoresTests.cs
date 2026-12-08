using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using PuntoMarket.Productos.Adapters.Out.Persistence;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Domain;
using PuntoMarket.Productos.Tests.UseCases;

namespace PuntoMarket.Productos.Tests;

public sealed class PostgresAdaptadoresTests
{
    // Ninguna prueba de esta clase abre conexiones: el destino deliberadamente no se utiliza.
    private static NpgsqlDataSource Source() => NpgsqlDataSource.Create("Host=127.0.0.1;Port=1;Database=no_conectar;Username=test");

    public static IEnumerable<object?[]> LineasInvalidas()
    {
        yield return [null];
        yield return [Array.Empty<LineaStock>()];
        yield return [new LineaStock[] { null! }];
        yield return [new[] { new LineaStock(0, 1) }];
        yield return [new[] { new LineaStock(-1, 1) }];
        yield return [new[] { new LineaStock(1, 0) }];
        yield return [new[] { new LineaStock(1, -1) }];
        yield return [new[] { new LineaStock(1, int.MaxValue), new LineaStock(1, 1) }];
    }

    [Theory] [MemberData(nameof(LineasInvalidas))]
    public async Task DescuentoRechazaLineasInvalidasAntesDeConectar(IReadOnlyList<LineaStock>? lineas)
    {
        await using var source = Source();
        var resultado = await new PostgresStockRepository(source).DescontarAsync(lineas!, default);
        Assert.True(resultado.IsFailure);
        Assert.Equal(ErrorType.Validation, resultado.Error.Type);
        Assert.Equal("Stock.LineasInvalidas", resultado.Error.Code);
        Assert.False(string.IsNullOrWhiteSpace(resultado.Error.Message));
    }

    [Theory] [MemberData(nameof(LineasInvalidas))]
    public async Task RestauracionRechazaLineasInvalidasAntesDeConectar(IReadOnlyList<LineaStock>? lineas)
    {
        await using var source = Source();
        var error = await Assert.ThrowsAsync<ArgumentException>(() => new PostgresStockRepository(source).RestaurarAsync(lineas!, default));
        Assert.Equal("lineas", error.ParamName);
    }

    [Fact]
    public async Task RepositoriosRespetanCancelacionAntesDeConectar()
    {
        await using var source = Source();
        using var cancelacion = new CancellationTokenSource();
        cancelacion.Cancel();
        var stock = new PostgresStockRepository(source);
        var mensajes = new PostgresMensajesProcesadosRepository(source);
        var lineas = new[] { new LineaStock(1, 1) };
        var id = Guid.NewGuid().ToString();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stock.DescontarAsync(lineas, cancelacion.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => stock.RestaurarAsync(lineas, cancelacion.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => mensajes.YaProcesadoAsync(id, cancelacion.Token));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => mensajes.MarcarAsync(id, cancelacion.Token));
    }

    public static IEnumerable<object?[]> IdentificadoresInvalidos()
    {
        yield return [null];
        yield return [""];
        yield return [" \t"];
        yield return ["no-es-guid"];
        yield return [Guid.Empty.ToString()];
        yield return [" " + Guid.NewGuid().ToString()];
        yield return [Guid.NewGuid().ToString() + " "];
        yield return [new string('a', 65)];
    }

    [Theory] [MemberData(nameof(IdentificadoresInvalidos))]
    public async Task MensajesRechazanIdentificadorInvalidoSinCorregirloNiConectar(string? id)
    {
        await using var source = Source();
        var repo = new PostgresMensajesProcesadosRepository(source);
        Assert.Equal("mensajeId", (await Assert.ThrowsAsync<ArgumentException>(() => repo.YaProcesadoAsync(id!, default))).ParamName);
        Assert.Equal("mensajeId", (await Assert.ThrowsAsync<ArgumentException>(() => repo.MarcarAsync(id!, default))).ParamName);
    }

    [Fact]
    public async Task RegistroEsScopedRepetibleYReutilizaDataSourceSinAbrirConexiones()
    {
        await using var source = Source();
        var servicios = new ServiceCollection();
        servicios.AddSingleton(source);
        Assert.Same(servicios, servicios.AddProductosStock());
        servicios.AddProductosStock();
        Assert.Single(servicios, s => s.ServiceType == typeof(IStockRepository));
        Assert.Single(servicios, s => s.ServiceType == typeof(IMensajesProcesadosRepository));
        Assert.All(servicios.Where(s => s.ServiceType == typeof(IStockRepository) || s.ServiceType == typeof(IMensajesProcesadosRepository)),
            s => Assert.Equal(ServiceLifetime.Scoped, s.Lifetime));
        Assert.DoesNotContain(servicios, s => s.ServiceType.FullName == "Microsoft.Extensions.Hosting.IHostedService");
        using var provider = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
        using var a = provider.CreateScope();
        using var b = provider.CreateScope();
        Assert.IsType<PostgresStockRepository>(a.ServiceProvider.GetRequiredService<IStockRepository>());
        Assert.IsType<PostgresMensajesProcesadosRepository>(a.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
        Assert.Same(a.ServiceProvider.GetRequiredService<IStockRepository>(), a.ServiceProvider.GetRequiredService<IStockRepository>());
        Assert.NotSame(a.ServiceProvider.GetRequiredService<IStockRepository>(), b.ServiceProvider.GetRequiredService<IStockRepository>());
        Assert.NotSame(a.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>(), b.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
        Assert.Same(source, b.ServiceProvider.GetRequiredService<NpgsqlDataSource>());
    }

    [Fact]
    public void RegistroConservaImplementacionesPrevias()
    {
        var dobles = new DoblesProcesamientoVentas();
        var servicios = new ServiceCollection();
        servicios.AddScoped<IStockRepository>(_ => dobles.Stock);
        servicios.AddScoped<IMensajesProcesadosRepository>(_ => dobles.Mensajes);
        servicios.AddProductosStock();
        using var provider = servicios.BuildServiceProvider();
        using var scope = provider.CreateScope();
        Assert.Same(dobles.Stock, scope.ServiceProvider.GetRequiredService<IStockRepository>());
        Assert.Same(dobles.Mensajes, scope.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
    }
}
