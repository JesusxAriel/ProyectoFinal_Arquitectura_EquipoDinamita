using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PuntoMarket.Productos.Adapters.In.Messaging;
using PuntoMarket.Productos.Application.Eventos;
using PuntoMarket.Productos.Application.Ports.In;
using PuntoMarket.Productos.Application.Ports.Out;
using PuntoMarket.Productos.Application.UseCases;
using PuntoMarket.Productos.Domain;
using PuntoMarket.Productos.Tests.UseCases;
using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging;

public sealed class ProductosMensajeriaDependencyInjectionTests
{
    [Fact]
    public void Valida_argumentos_antes_de_modificar_la_coleccion()
    {
        var servicios = new ServiceCollection();
        Assert.Throws<ArgumentNullException>(() => DependencyInjection.AddProductosMensajeria(null!, Configuracion()));
        Assert.Throws<ArgumentNullException>(() => servicios.AddProductosMensajeria(null!));
        Assert.Empty(servicios);
    }

    [Fact]
    public void Devuelve_la_misma_coleccion_y_registra_singletons_compartidos_entre_scopes()
    {
        var servicios = ServiciosConRepositorios();
        Assert.Same(servicios, servicios.AddProductosMensajeria(Configuracion()));
        using var proveedor = CrearProveedor(servicios);
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        var opciones = proveedor.GetRequiredService<RabbitMqOpciones>();
        Assert.Equal("sin-red.invalid", opciones.Host);
        Assert.Equal("saga.exchange", opciones.Exchange);
        foreach (var tipo in new[] { typeof(RabbitMqOpciones), typeof(ConexionRabbitMq), typeof(RabbitPublisher), typeof(IEventPublisher) })
        {
            Assert.Equal(ServiceLifetime.Singleton, Assert.Single(servicios, s => s.ServiceType == tipo).Lifetime);
            Assert.Same(proveedor.GetRequiredService(tipo), primero.ServiceProvider.GetRequiredService(tipo));
            Assert.Same(proveedor.GetRequiredService(tipo), segundo.ServiceProvider.GetRequiredService(tipo));
        }
        Assert.Same(proveedor.GetRequiredService<RabbitPublisher>(), proveedor.GetRequiredService<IEventPublisher>());
        Assert.NotNull(proveedor.GetRequiredService<ILogger<ConexionRabbitMq>>());
        Assert.NotNull(proveedor.GetRequiredService<ILogger<RabbitConsumerProductos>>());
    }

    [Theory]
    [InlineData(typeof(IProcesarVentaCreada), typeof(ProcesarVentaCreada))]
    [InlineData(typeof(IProcesarVentaAnulada), typeof(ProcesarVentaAnulada))]
    public async Task Procesadores_scoped_resuelven_con_repositorios_falsos_sin_ciclos(Type puerto, Type implementacion)
    {
        var servicios = ServiciosConRepositorios();
        servicios.AddProductosMensajeria(Configuracion());
        var registro = Assert.Single(servicios, s => s.ServiceType == puerto);
        Assert.Equal(ServiceLifetime.Scoped, registro.Lifetime);
        Assert.Equal(implementacion, registro.ImplementationType);
        using var proveedor = CrearProveedor(servicios);
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        var procesador = primero.ServiceProvider.GetRequiredService(puerto);
        Assert.IsType(implementacion, procesador);
        Assert.Same(procesador, primero.ServiceProvider.GetRequiredService(puerto));
        Assert.NotSame(procesador, segundo.ServiceProvider.GetRequiredService(puerto));
        Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService(puerto));

        // Un duplicado termina correctamente sin publicar ni abrir la conexión RabbitMQ.
        var repositorios = primero.ServiceProvider.GetRequiredService<DoblesProcesamientoVentas>();
        repositorios.Mensajes.Procesados.Add(DoblesProcesamientoVentas.MensajeId);
        var resultado = procesador switch
        {
            IProcesarVentaCreada creada => await creada.EjecutarAsync(DoblesProcesamientoVentas.Creada(), default),
            IProcesarVentaAnulada anulada => await anulada.EjecutarAsync(DoblesProcesamientoVentas.Anulada(), default),
            _ => throw new InvalidOperationException()
        };
        Assert.True(resultado.IsSuccess);
        Assert.Equal(new[] { "consultar" }, repositorios.Orden);
        Assert.Empty(segundo.ServiceProvider.GetRequiredService<DoblesProcesamientoVentas>().Orden);
    }

    [Fact]
    public void Repetir_la_extension_no_duplica_registros_y_conserva_otros_hospedados()
    {
        var servicios = ServiciosConRepositorios();
        servicios.AddHostedService<OtroHospedado>();
        var configuracion = Configuracion();
        servicios.AddProductosMensajeria(configuracion);
        var registros = servicios.ToArray();
        servicios.AddProductosMensajeria(configuracion).AddProductosMensajeria(configuracion);
        Assert.Equal(registros, servicios.ToArray());
        using var proveedor = CrearProveedor(servicios);
        using var scope = proveedor.CreateScope();
        var hospedados = proveedor.GetServices<IHostedService>().ToArray();
        Assert.Equal(2, hospedados.Length);
        Assert.IsType<OtroHospedado>(hospedados[0]);
        var consumidor = Assert.IsType<RabbitConsumerProductos>(hospedados[1]);
        Assert.Null(consumidor.ExecuteTask);
        Assert.Same(consumidor, scope.ServiceProvider.GetServices<IHostedService>().OfType<RabbitConsumerProductos>().Single());
        Assert.Equal(ServiceLifetime.Singleton, Assert.Single(servicios,
            s => s.ServiceType == typeof(IHostedService) && s.ImplementationType == typeof(RabbitConsumerProductos)).Lifetime);
    }

    [Fact]
    public void Conserva_opciones_conexion_publicador_y_logging_personalizados()
    {
        var servicios = ServiciosConRepositorios();
        var opciones = new RabbitMqOpciones(RabbitMqOpcionesTests.Configuracion("Host", "personalizado.invalid"));
        using var conexion = new ConexionRabbitMq(opciones, () => throw new InvalidOperationException("No debe conectar."),
            (_, _) => throw new InvalidOperationException("No debe reintentar."), NullLogger<ConexionRabbitMq>.Instance);
        var publicador = new RabbitPublisher(_ => throw new InvalidOperationException("No debe abrir canales."), opciones, TimeSpan.FromSeconds(1));
        using var logging = new NullLoggerFactory();
        servicios.AddSingleton(opciones);
        servicios.AddSingleton(conexion);
        servicios.AddSingleton(publicador);
        servicios.AddSingleton<ILoggerFactory>(logging);
        var previos = servicios.ToArray();
        servicios.AddProductosMensajeria(Configuracion());
        foreach (var registro in previos) Assert.Contains(registro, servicios);
        using var proveedor = CrearProveedor(servicios);
        Assert.Same(opciones, proveedor.GetRequiredService<RabbitMqOpciones>());
        Assert.Same(conexion, proveedor.GetRequiredService<ConexionRabbitMq>());
        Assert.Same(publicador, proveedor.GetRequiredService<RabbitPublisher>());
        Assert.Same(publicador, proveedor.GetRequiredService<IEventPublisher>());
        Assert.Same(logging, proveedor.GetRequiredService<ILoggerFactory>());
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Conserva_publicador_personalizado_scoped_sin_capturarlo_en_el_consumidor(bool registrarAntes)
    {
        var servicios = ServiciosConRepositorios();
        if (registrarAntes) RegistrarPublicadorPersonalizado(servicios);
        servicios.AddProductosMensajeria(Configuracion());
        if (!registrarAntes) RegistrarPublicadorPersonalizado(servicios);
        servicios.AddProductosMensajeria(Configuracion());
        Assert.Equal(ServiceLifetime.Scoped, Assert.Single(servicios, s => s.ServiceType == typeof(IEventPublisher)).Lifetime);
        using var proveedor = CrearProveedor(servicios);
        using var primero = proveedor.CreateScope();
        using var segundo = proveedor.CreateScope();
        var uno = Assert.IsType<PublicadorPersonalizado>(primero.ServiceProvider.GetRequiredService<IEventPublisher>());
        var otro = Assert.IsType<PublicadorPersonalizado>(segundo.ServiceProvider.GetRequiredService<IEventPublisher>());
        Assert.Same(uno, primero.ServiceProvider.GetRequiredService<IEventPublisher>());
        Assert.NotSame(uno, otro);
        Assert.Same(proveedor.GetRequiredService<RabbitPublisher>(), uno.Base);
        Assert.Same(uno.Base, otro.Base);
        Assert.NotSame(uno.Dependencia, otro.Dependencia);
        Assert.IsType<ProcesarVentaCreada>(primero.ServiceProvider.GetRequiredService<IProcesarVentaCreada>());
        Assert.Null(Assert.IsType<RabbitConsumerProductos>(Assert.Single(proveedor.GetServices<IHostedService>())).ExecuteTask);
    }

    [Fact]
    public void Conserva_procesadores_y_repositorios_previamente_registrados()
    {
        var servicios = ServiciosConRepositorios();
        servicios.AddScoped<IProcesarVentaCreada, ProcesadorPersonalizado>();
        servicios.AddScoped<IProcesarVentaAnulada, ProcesadorPersonalizado>();
        var previos = servicios.ToArray();
        servicios.AddProductosMensajeria(Configuracion());
        foreach (var registro in previos) Assert.Same(registro, Assert.Single(servicios, s => s.ServiceType == registro.ServiceType));
        using var proveedor = CrearProveedor(servicios);
        using var scope = proveedor.CreateScope();
        Assert.IsType<ProcesadorPersonalizado>(scope.ServiceProvider.GetRequiredService<IProcesarVentaCreada>());
        Assert.IsType<ProcesadorPersonalizado>(scope.ServiceProvider.GetRequiredService<IProcesarVentaAnulada>());
        var dobles = scope.ServiceProvider.GetRequiredService<DoblesProcesamientoVentas>();
        Assert.Same(dobles.Stock, scope.ServiceProvider.GetRequiredService<IStockRepository>());
        Assert.Same(dobles.Mensajes, scope.ServiceProvider.GetRequiredService<IMensajesProcesadosRepository>());
    }

    [Fact]
    public void Registrar_y_resolver_no_abre_red_no_ejecuta_repositorios_ni_resuelve_scopes_desde_el_singleton()
    {
        var servicios = new ServiceCollection();
        var opciones = new RabbitMqOpciones(Configuracion());
        var aperturas = 0;
        var repositorios = 0;
        var procesadores = 0;
        using var conexion = new ConexionRabbitMq(opciones, () =>
        {
            aperturas++;
            throw new InvalidOperationException("No debe abrir red.");
        }, (_, _) => throw new InvalidOperationException("No debe esperar."), NullLogger<ConexionRabbitMq>.Instance);
        servicios.AddSingleton(conexion);
        servicios.AddScoped<IStockRepository>(_ => { repositorios++; throw new InvalidOperationException("No debe resolver repositorios."); });
        servicios.AddScoped<IMensajesProcesadosRepository>(_ => { repositorios++; throw new InvalidOperationException("No debe resolver repositorios."); });
        servicios.AddScoped<IProcesarVentaCreada>(_ => { procesadores++; throw new InvalidOperationException("No debe resolver procesadores."); });
        servicios.AddScoped<IProcesarVentaAnulada>(_ => { procesadores++; throw new InvalidOperationException("No debe resolver procesadores."); });
        servicios.AddProductosMensajeria(Configuracion());
        using var proveedor = CrearProveedor(servicios);
        Assert.Same(conexion, proveedor.GetRequiredService<ConexionRabbitMq>());
        Assert.NotNull(proveedor.GetRequiredService<RabbitMqOpciones>());
        Assert.Same(proveedor.GetRequiredService<RabbitPublisher>(), proveedor.GetRequiredService<IEventPublisher>());
        Assert.Null(Assert.IsType<RabbitConsumerProductos>(Assert.Single(proveedor.GetServices<IHostedService>())).ExecuteTask);
        Assert.Equal(0, aperturas);
        Assert.Equal(0, repositorios);
        Assert.Equal(0, procesadores);
    }

    [Theory]
    [InlineData(typeof(IStockRepository))]
    [InlineData(typeof(IMensajesProcesadosRepository))]
    public void Dependencia_faltante_falla_explicitamente_al_validar_y_resolver_los_procesadores(Type faltante)
    {
        var servicios = ServiciosConRepositorios();
        servicios.RemoveAll(faltante);
        servicios.AddProductosMensajeria(Configuracion());
        Assert.DoesNotContain(servicios, s => s.ServiceType == faltante);
        var error = Assert.Throws<AggregateException>(() => CrearProveedor(servicios));
        Assert.Contains(faltante.FullName!, error.ToString());
        using var proveedor = servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });
        using var scope = proveedor.CreateScope();
        Assert.Contains(faltante.FullName!, Assert.Throws<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<IProcesarVentaCreada>()).Message);
        Assert.Contains(faltante.FullName!, Assert.Throws<InvalidOperationException>(
            () => scope.ServiceProvider.GetRequiredService<IProcesarVentaAnulada>()).Message);
    }

    [Fact]
    public void Extension_no_inventa_repositorios_de_produccion()
    {
        var servicios = new ServiceCollection();
        servicios.AddProductosMensajeria(Configuracion());
        Assert.DoesNotContain(servicios, s => s.ServiceType == typeof(IStockRepository) || s.ServiceType == typeof(IMensajesProcesadosRepository));
        Assert.Throws<AggregateException>(() => CrearProveedor(servicios));
    }

    [Theory]
    [InlineData("Host", null)]
    [InlineData("User", "")]
    [InlineData("Password", "   ")]
    [InlineData("Exchange", "otro.exchange")]
    public void Configuracion_se_valida_al_resolver_sin_exponer_credenciales(string clave, string? valor)
    {
        var servicios = ServiciosConRepositorios();
        servicios.AddProductosMensajeria(RabbitMqOpcionesTests.Configuracion(clave, valor));
        using var proveedor = CrearProveedor(servicios);
        var error = Assert.Throws<InvalidOperationException>(() => proveedor.GetRequiredService<RabbitMqOpciones>());
        Assert.Contains($"RabbitMQ:{clave}", error.Message);
        Assert.DoesNotContain("valor-simulado", error.Message);
    }

    private static IConfiguration Configuracion() => RabbitMqOpcionesTests.Configuracion("Host", "sin-red.invalid");

    private static ServiceProvider CrearProveedor(IServiceCollection servicios) =>
        servicios.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true, ValidateOnBuild = true });

    private static ServiceCollection ServiciosConRepositorios()
    {
        var servicios = new ServiceCollection();
        servicios.AddScoped<DoblesProcesamientoVentas>();
        servicios.AddScoped<IStockRepository>(p => p.GetRequiredService<DoblesProcesamientoVentas>().Stock);
        servicios.AddScoped<IMensajesProcesadosRepository>(p => p.GetRequiredService<DoblesProcesamientoVentas>().Mensajes);
        return servicios;
    }

    private static void RegistrarPublicadorPersonalizado(IServiceCollection servicios) =>
        servicios.Replace(ServiceDescriptor.Scoped<IEventPublisher>(p => new PublicadorPersonalizado(
            p.GetRequiredService<RabbitPublisher>(), p.GetRequiredService<DoblesProcesamientoVentas>())));

    private sealed class PublicadorPersonalizado(RabbitPublisher publisher, DoblesProcesamientoVentas dependencia) : IEventPublisher
    {
        public RabbitPublisher Base { get; } = publisher;
        public DoblesProcesamientoVentas Dependencia { get; } = dependencia;
        public Task PublicarAsync(string routingKey, object evento, CancellationToken ct = default) =>
            Base.PublicarAsync(routingKey, evento, ct);
    }

    private sealed class ProcesadorPersonalizado : IProcesarVentaCreada, IProcesarVentaAnulada
    {
        public Task<Result> EjecutarAsync(VentaCreadaEvento evento, CancellationToken ct) => Task.FromResult(Result.Success());
        public Task<Result> EjecutarAsync(VentaAnuladaEvento evento, CancellationToken ct) => Task.FromResult(Result.Success());
    }

    private sealed class OtroHospedado : IHostedService
    {
        public Task StartAsync(CancellationToken cancellationToken) => throw new InvalidOperationException("No debe iniciarse el host.");
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
