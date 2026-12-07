using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Persistence;
using PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Initialization;

public sealed class VentasInfrastructureTests
{
    [Fact]
    public async Task El_recurso_embebido_coincide_exactamente_con_la_migracion_original()
    {
        var ensamblado = typeof(VentasDatabaseInitializer).Assembly;
        Assert.Contains(VentasDatabaseInitializer.NombreRecurso, ensamblado.GetManifestResourceNames());
        var directorio = new DirectoryInfo(AppContext.BaseDirectory);
        while (directorio is not null && !File.Exists(Path.Combine(directorio.FullName, "Migrations", "001_ventas.sql")))
            directorio = directorio.Parent;
        Assert.NotNull(directorio);
        var original = await File.ReadAllTextAsync(Path.Combine(directorio.FullName, "Migrations", "001_ventas.sql"));

        Assert.Equal(original, await VentasDatabaseInitializer.LeerScriptAsync(default));
        Assert.False(string.IsNullOrWhiteSpace(original));
    }

    [Fact]
    public void Registra_una_fabrica_singleton_y_un_solo_servicio_de_inicio()
    {
        var configuracion = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:MySqlConnection"] = "Server=localhost;Database=ventas_pruebas"
        }).Build();
        var servicios = new ServiceCollection();
        Assert.Same(servicios, servicios.AddVentasInfrastructure(configuracion));
        servicios.AddVentasInfrastructure(configuracion);
        using var proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions
        {
            ValidateOnBuild = true,
            ValidateScopes = true
        });
        using var alcance = proveedor.CreateScope();

        var fabrica = proveedor.GetRequiredService<ConexionMySql>();
        Assert.Same(fabrica, alcance.ServiceProvider.GetRequiredService<ConexionMySql>());
        using var conexion = fabrica.CrearConexion();
        Assert.Equal("ventas_pruebas", conexion.Database);
        var inicializador = Assert.IsType<VentasDatabaseInitializer>(Assert.Single(proveedor.GetServices<IHostedService>()));
        Assert.Same(inicializador, Assert.Single(alcance.ServiceProvider.GetServices<IHostedService>()));
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(servicios, s => s.ServiceType == typeof(ConexionMySql)).Lifetime);
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(servicios, s => s.ServiceType == typeof(IHostedService)).Lifetime);
    }

    [Fact]
    public async Task El_servicio_registrado_propaga_la_configuracion_ausente_al_iniciar()
    {
        var servicios = new ServiceCollection();
        servicios.AddVentasInfrastructure(new ConfigurationBuilder().Build());
        using var proveedor = servicios.BuildServiceProvider();
        var inicializador = Assert.Single(proveedor.GetServices<IHostedService>());

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => inicializador.StartAsync(default));

        Assert.Contains("ConnectionStrings:MySqlConnection", error.Message);
    }
}
