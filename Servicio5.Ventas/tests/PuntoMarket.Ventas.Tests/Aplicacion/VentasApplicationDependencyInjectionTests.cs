using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Ventas.Application;
using PuntoMarket.Ventas.Application.Comunes;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Application.Ports.Comunes;
using PuntoMarket.Ventas.Application.UseCases;
using PuntoMarket.Ventas.Tests.Aplicacion.Dobles;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion;

public class VentasApplicationDependencyInjectionTests
{
    private static ServiceProvider Proveedor()
    {
        var servicios = new ServiceCollection();

        servicios.AddScoped<IVentaRepository>(_ => new RepositorioVentasFalso());
        servicios.AddScoped<IClientesClient>(_ => new ClientesFalso());
        servicios.AddScoped<IBitacoraSagaRepository>(_ => new BitacoraFalsa());
        servicios.AddScoped<IMensajesProcesadosRepository>(_ => new MensajesProcesadosFalso());
        servicios.AddSingleton<IEventPublisher>(_ => new PublicadorDeVentasFalso());

        return servicios.AddVentasApplication().BuildServiceProvider(validateScopes: true);
    }

    [Fact]
    public void Registra_los_tres_casos_de_uso_que_pide_el_controlador()
    {
        using var proveedor = Proveedor();
        using var ambito = proveedor.CreateScope();

        Assert.IsType<CrearVenta>(ambito.ServiceProvider.GetRequiredService<ICrearVenta>());
        Assert.IsType<ConsultarVentas>(ambito.ServiceProvider.GetRequiredService<IConsultarVentas>());
        Assert.IsType<AnularVenta>(ambito.ServiceProvider.GetRequiredService<IAnularVenta>());
    }

    [Fact]
    public void Registra_los_dos_casos_de_uso_que_consume_la_cola_de_ventas()
    {
        using var proveedor = Proveedor();
        using var ambito = proveedor.CreateScope();

        Assert.IsType<ProcesarStockDescontado>(
            ambito.ServiceProvider.GetRequiredService<IProcesarStockDescontado>());
        Assert.IsType<ProcesarStockFallido>(
            ambito.ServiceProvider.GetRequiredService<IProcesarStockFallido>());
    }

    [Fact]
    public void Registra_el_reloj_del_sistema_una_sola_vez()
    {
        using var proveedor = Proveedor();

        var primero = proveedor.GetRequiredService<IReloj>();
        var segundo = proveedor.GetRequiredService<IReloj>();

        Assert.IsType<RelojSistema>(primero);
        Assert.Same(primero, segundo);
    }

    [Fact]
    public void No_reemplaza_un_reloj_ya_registrado()
    {
        var servicios = new ServiceCollection();
        var relojPropio = new RelojFijo();
        servicios.AddSingleton<IReloj>(relojPropio);

        using var proveedor = servicios.AddVentasApplication().BuildServiceProvider();

        Assert.Same(relojPropio, proveedor.GetRequiredService<IReloj>());
    }

    [Fact]
    public void Devuelve_la_misma_coleccion_para_poder_encadenar()
    {
        var servicios = new ServiceCollection();

        Assert.Same(servicios, servicios.AddVentasApplication());
    }

    [Fact]
    public void No_acepta_una_coleccion_nula()
    {
        Assert.Throws<ArgumentNullException>(() => DependencyInjection.AddVentasApplication(null!));
    }
}
