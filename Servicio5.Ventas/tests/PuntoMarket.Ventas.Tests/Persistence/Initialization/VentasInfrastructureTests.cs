using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using PuntoMarket.Ventas.Infrastructure.Outbox;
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
    public void Resuelve_IVentaRepository_scoped_con_la_fabrica_singleton()
    {
        var servicios = new ServiceCollection();
        Assert.Same(servicios, servicios.AddVentasInfrastructure(Configuracion()));
        using var proveedor = CrearProveedor(servicios);
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        var registro = Assert.Single(servicios, s => s.ServiceType == typeof(IVentaRepository));
        Assert.Equal(ServiceLifetime.Scoped, registro.Lifetime);
        Assert.Equal(typeof(MySqlVentaRepository), registro.ImplementationType);
        var venta = Assert.IsType<MySqlVentaRepository>(primero.ServiceProvider.GetRequiredService<IVentaRepository>());
        Assert.Same(venta, primero.ServiceProvider.GetRequiredService<IVentaRepository>());
        Assert.NotSame(venta, segundo.ServiceProvider.GetRequiredService<IVentaRepository>());
        Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService<IVentaRepository>());
        var fabrica = proveedor.GetRequiredService<ConexionMySql>();
        Assert.Same(fabrica, primero.ServiceProvider.GetRequiredService<ConexionMySql>());
        Assert.Same(fabrica, segundo.ServiceProvider.GetRequiredService<ConexionMySql>());
    }

    [Fact]
    public void Repetir_infraestructura_no_duplica_repositorios_fabrica_ni_inicializador()
    {
        var servicios = new ServiceCollection();
        var configuracion = Configuracion();
        servicios.AddVentasInfrastructure(configuracion);
        var registros = servicios.ToArray();
        servicios.AddVentasInfrastructure(configuracion).AddVentasInfrastructure(configuracion);
        Assert.Equal(registros, servicios.ToArray());
        foreach (var tipo in new[] { typeof(IVentaRepository), typeof(IBitacoraSagaRepository), typeof(IMensajesProcesadosRepository) })
            Assert.Equal(ServiceLifetime.Scoped, Assert.Single(servicios, s => s.ServiceType == tipo).Lifetime);
        Assert.Single(servicios, s => s.ServiceType == typeof(ConexionMySql));
        using var proveedor = CrearProveedor(servicios);
        Assert.IsType<VentasDatabaseInitializer>(Assert.Single(proveedor.GetServices<IHostedService>()));
    }

    [Fact]
    public void Todos_los_repositorios_reutilizan_el_registro_singleton_sin_crear_conexiones_al_resolver()
    {
        var configuracion = new ConfigurationBuilder().Build();
        var fabrica = new ConexionMySql(configuracion);
        var activaciones = 0;
        var servicios = new ServiceCollection();
        servicios.AddSingleton<ConexionMySql>(_ => { activaciones++; return fabrica; });
        servicios.AddVentasInfrastructure(configuracion);
        using var proveedor = CrearProveedor(servicios);
        Assert.Equal(0, activaciones);
        for (var i = 0; i < 2; i++)
        {
            using var scope = proveedor.CreateScope();
            Assert.IsType<MySqlVentaRepository>(scope.ServiceProvider.GetRequiredService<IVentaRepository>());
            Assert.IsType<MySqlBitacoraSagaRepository>(scope.ServiceProvider.GetRequiredService<IBitacoraSagaRepository>());
            Assert.IsType<MySqlMensajesProcesadosRepository>(scope.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
            Assert.Same(fabrica, scope.ServiceProvider.GetRequiredService<ConexionMySql>());
        }
        Assert.IsType<VentasDatabaseInitializer>(Assert.Single(proveedor.GetServices<IHostedService>()));
        Assert.Equal(1, activaciones);
        // Sin cadena, crear una conexión fallaría; la resolución anterior no la solicitó.
        Assert.Throws<InvalidOperationException>(() => fabrica.CrearConexion());
    }

    [Fact]
    public void Conserva_un_registro_previo_personalizado_de_IVentaRepository()
    {
        var servicios = new ServiceCollection();
        var activaciones = 0;
        servicios.AddScoped<IVentaRepository>(p =>
        {
            activaciones++;
            return new MySqlVentaRepository(p.GetRequiredService<ConexionMySql>());
        });
        var previo = Assert.Single(servicios);
        servicios.AddVentasInfrastructure(Configuracion()).AddVentasInfrastructure(Configuracion());
        Assert.Same(previo, Assert.Single(servicios, s => s.ServiceType == typeof(IVentaRepository)));
        using var proveedor = CrearProveedor(servicios);
        using var scope = proveedor.CreateScope();
        var repositorio = scope.ServiceProvider.GetRequiredService<IVentaRepository>();
        Assert.IsType<MySqlVentaRepository>(repositorio);
        Assert.Same(repositorio, scope.ServiceProvider.GetRequiredService<IVentaRepository>());
        Assert.Equal(1, activaciones);
    }

    [Fact]
    public void Composicion_con_mensajeria_y_Outbox_resuelve_sin_ciclos_ni_iniciar_trabajadores()
    {
        var configuracion = Configuracion();
        var servicios = new ServiceCollection();
        servicios.AddSingleton<IConfiguration>(configuracion);
        servicios.AddScoped<IProcesarStockDescontado>(_ => throw new InvalidOperationException("No debe resolver casos de uso al componer."));
        servicios.AddScoped<IProcesarStockFallido>(_ => throw new InvalidOperationException("No debe resolver casos de uso al componer."));
        servicios.AddVentasInfrastructure(configuracion);
        servicios.AddVentasMensajeria(configuracion);
        servicios.AddVentasOutbox();
        var registros = servicios.ToArray();
        servicios.AddVentasInfrastructure(configuracion);
        servicios.AddVentasMensajeria(configuracion);
        servicios.AddVentasOutbox();
        Assert.Equal(registros, servicios.ToArray());
        using var proveedor = CrearProveedor(servicios);
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        foreach (var tipo in new[] { typeof(IVentaRepository), typeof(IBitacoraSagaRepository), typeof(IMensajesProcesadosRepository) })
        {
            var instancia = primero.ServiceProvider.GetRequiredService(tipo);
            Assert.Same(instancia, primero.ServiceProvider.GetRequiredService(tipo));
            Assert.NotSame(instancia, segundo.ServiceProvider.GetRequiredService(tipo));
            Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService(tipo));
        }
        Assert.IsType<MySqlVentaRepository>(primero.ServiceProvider.GetRequiredService<IVentaRepository>());
        Assert.IsType<OutboxMySqlRepository>(proveedor.GetRequiredService<IOutboxRepository>());
        Assert.Same(proveedor.GetRequiredService<IOutboxRepository>(), primero.ServiceProvider.GetRequiredService<IOutboxRepository>());
        Assert.IsType<OutboxEventPublisher>(proveedor.GetRequiredService<IEventPublisher>());
        Assert.IsType<RabbitPublisher>(proveedor.GetRequiredService<RabbitPublisher>());
        var hospedados = proveedor.GetServices<IHostedService>().ToArray();
        Assert.Equal(3, hospedados.Length);
        Assert.IsType<VentasDatabaseInitializer>(hospedados[0]);
        Assert.Null(Assert.IsType<RabbitConsumerVentas>(hospedados[1]).ExecuteTask);
        Assert.Same(proveedor.GetRequiredService<OutboxDispatcher>(), hospedados[2]);
        Assert.Null(proveedor.GetRequiredService<OutboxDispatcher>().ExecuteTask);
    }

    private static IConfiguration Configuracion() => new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
    {
        ["ConnectionStrings:MySqlConnection"] = "Server=sin-red.invalid;Database=ventas_pruebas_di;Connection Timeout=1",
        ["RabbitMQ:Host"] = "sin-red.invalid",
        ["RabbitMQ:User"] = "usuario-simulado",
        ["RabbitMQ:Password"] = "clave-simulada",
        ["RabbitMQ:Exchange"] = "saga.exchange"
    }).Build();

    private static ServiceProvider CrearProveedor(IServiceCollection servicios) =>
        servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });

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
