using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Infrastructure;
using PuntoMarket.Ventas.Infrastructure.Messaging;
using PuntoMarket.Ventas.Infrastructure.Persistence.Initialization;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Messaging;

public sealed class VentasMensajeriaDependencyInjectionTests
{
    [Fact]
    public void Valida_argumentos_sin_modificar_la_coleccion()
    {
        var servicios = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(() => DependencyInjection.AddVentasMensajeria(null!, Configuracion()));
        Assert.Throws<ArgumentNullException>(() => servicios.AddVentasMensajeria(null!));

        Assert.Empty(servicios);
    }

    [Fact]
    public void Registra_singletons_y_resuelve_el_puerto_como_la_misma_instancia_concreta()
    {
        var servicios = new ServiceCollection();
        Assert.Same(servicios, servicios.AddVentasMensajeria(Configuracion()));
        using var proveedor = CrearProveedor(servicios);
        using var alcance = proveedor.CreateScope();

        var opciones = proveedor.GetRequiredService<RabbitMqOpciones>();
        Assert.Equal("sin-red.invalid", opciones.Host);
        Assert.Equal("saga.exchange", opciones.Exchange);
        Assert.Same(opciones, alcance.ServiceProvider.GetRequiredService<RabbitMqOpciones>());
        Assert.Same(proveedor.GetRequiredService<ConexionRabbitMq>(), alcance.ServiceProvider.GetRequiredService<ConexionRabbitMq>());
        var publisher = proveedor.GetRequiredService<RabbitPublisher>();
        Assert.Same(publisher, proveedor.GetRequiredService<IEventPublisher>());
        Assert.Same(publisher, alcance.ServiceProvider.GetRequiredService<RabbitPublisher>());
        Assert.Same(publisher, alcance.ServiceProvider.GetRequiredService<IEventPublisher>());
        foreach (var tipo in new[] { typeof(RabbitMqOpciones), typeof(ConexionRabbitMq), typeof(RabbitPublisher), typeof(IEventPublisher) })
            Assert.Equal(ServiceLifetime.Singleton, Assert.Single(servicios, s => s.ServiceType == tipo).Lifetime);
        Assert.Equal(typeof(ConexionRabbitMq), Assert.Single(servicios, s => s.ServiceType == typeof(ConexionRabbitMq)).ImplementationType);
    }

    [Fact]
    public void Registra_un_solo_consumidor_y_conserva_el_inicializador_al_repetir_las_extensiones()
    {
        var servicios = new ServiceCollection();
        var configuracion = Configuracion();
        servicios.AddVentasInfrastructure(configuracion);
        servicios.AddVentasMensajeria(configuracion);
        servicios.AddVentasMensajeria(configuracion);
        servicios.AddVentasInfrastructure(configuracion);
        using var proveedor = CrearProveedor(servicios);
        using var alcance = proveedor.CreateScope();
        var hospedados = proveedor.GetServices<IHostedService>().ToArray();

        Assert.Equal(2, hospedados.Length);
        Assert.Single(hospedados, s => s is VentasDatabaseInitializer);
        var consumidor = Assert.IsType<RabbitConsumerVentas>(Assert.Single(hospedados, s => s is RabbitConsumerVentas));
        Assert.Null(consumidor.ExecuteTask);
        Assert.Same(consumidor, Assert.Single(alcance.ServiceProvider.GetServices<IHostedService>(), s => s is RabbitConsumerVentas));
        Assert.Equal(ServiceLifetime.Singleton,
            Assert.Single(servicios, s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(RabbitConsumerVentas)).Lifetime);
        foreach (var tipo in new[] { typeof(RabbitMqOpciones), typeof(ConexionRabbitMq), typeof(RabbitPublisher), typeof(IEventPublisher) })
            Assert.Single(servicios, s => s.ServiceType == tipo);
    }

    [Theory]
    [InlineData("Host", null)]
    [InlineData("User", "")]
    [InlineData("Password", "   ")]
    [InlineData("Exchange", "otro.exchange")]
    public void Configuracion_invalida_se_rechaza_al_resolver_las_opciones(string clave, string? valor)
    {
        var servicios = new ServiceCollection();
        servicios.AddVentasMensajeria(RabbitMqOpcionesTests.Configuracion(clave, valor));
        using var proveedor = CrearProveedor(servicios);

        var error = Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService<RabbitMqOpciones>());

        Assert.Contains($"RabbitMQ:{clave}", error.Message);
        Assert.DoesNotContain("valor-simulado", error.Message);
    }

    [Fact]
    public void Registro_y_resolucion_no_abren_red_ni_resuelven_casos_scoped_desde_la_raiz()
    {
        var servicios = new ServiceCollection();
        var opciones = new RabbitMqOpciones(Configuracion());
        var aperturas = 0;
        using var conexion = new ConexionRabbitMq(opciones, () =>
        {
            aperturas++;
            throw new Xunit.Sdk.XunitException("El registro o la resolución intentó abrir una conexión de red.");
        }, (_, _) => throw new Xunit.Sdk.XunitException("No debe esperar reintentos."), NullLogger<ConexionRabbitMq>.Instance);
        servicios.AddSingleton(conexion);
        servicios.AddScoped<IProcesarStockDescontado>(_ => throw new Xunit.Sdk.XunitException("No debe resolver el caso de uso al registrar mensajería."));
        servicios.AddScoped<IProcesarStockFallido>(_ => throw new Xunit.Sdk.XunitException("No debe resolver el caso de uso al registrar mensajería."));
        servicios.AddVentasMensajeria(Configuracion());
        Assert.Equal(0, aperturas);
        using var proveedor = CrearProveedor(servicios);

        Assert.Same(conexion, proveedor.GetRequiredService<ConexionRabbitMq>());
        Assert.NotNull(proveedor.GetRequiredService<RabbitMqOpciones>());
        Assert.Same(proveedor.GetRequiredService<RabbitPublisher>(), proveedor.GetRequiredService<IEventPublisher>());
        var consumidor = Assert.IsType<RabbitConsumerVentas>(Assert.Single(proveedor.GetServices<IHostedService>()));
        Assert.Null(consumidor.ExecuteTask);
        Assert.Equal(0, aperturas);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Decorador_simulado_scoped_reutiliza_la_base_sin_ciclos_y_no_es_sustituido(bool registrarAntes)
    {
        var servicios = new ServiceCollection();
        servicios.AddScoped<DependenciaScoped>();
        if (registrarAntes) RegistrarDecoradorSimulado(servicios);
        servicios.AddVentasMensajeria(Configuracion());
        if (!registrarAntes) RegistrarDecoradorSimulado(servicios);
        servicios.AddVentasMensajeria(Configuracion());
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(servicios, s => s.ServiceType == typeof(IEventPublisher)).Lifetime);
        using var proveedor = CrearProveedor(servicios);
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();

        var decorado = Assert.IsType<DecoradorSimulado>(primero.ServiceProvider.GetRequiredService<IEventPublisher>());
        var otro = Assert.IsType<DecoradorSimulado>(segundo.ServiceProvider.GetRequiredService<IEventPublisher>());
        var publisher = proveedor.GetRequiredService<RabbitPublisher>();
        Assert.Same(publisher, decorado.Base);
        Assert.Same(publisher, otro.Base);
        Assert.Same(decorado, primero.ServiceProvider.GetRequiredService<IEventPublisher>());
        Assert.NotSame(decorado, otro);
        Assert.NotSame(decorado.Dependencia, otro.Dependencia);
        Assert.Null(Assert.IsType<RabbitConsumerVentas>(Assert.Single(proveedor.GetServices<IHostedService>())).ExecuteTask);
    }

    private static void RegistrarDecoradorSimulado(IServiceCollection servicios) =>
        servicios.Replace(ServiceDescriptor.Scoped<IEventPublisher>(p =>
            new DecoradorSimulado(p.GetRequiredService<RabbitPublisher>(), p.GetRequiredService<DependenciaScoped>())));

    private static IConfiguration Configuracion() => RabbitMqOpcionesTests.Configuracion("Host", "sin-red.invalid");

    private static ServiceProvider CrearProveedor(IServiceCollection servicios) =>
        servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private sealed class DependenciaScoped
    {
        public DependenciaScoped() { }
    }

    private sealed class DecoradorSimulado(RabbitPublisher publisher, DependenciaScoped dependencia) : IEventPublisher
    {
        public RabbitPublisher Base { get; } = publisher;
        public DependenciaScoped Dependencia { get; } = dependencia;
        public Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default) =>
            Base.PublicarAsync(routingKey, evento, ct);
    }
}
