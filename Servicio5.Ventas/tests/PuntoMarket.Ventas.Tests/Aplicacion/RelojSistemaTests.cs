using PuntoMarket.Ventas.Application.Comunes;
using PuntoMarket.Ventas.Application.UseCases;
using Xunit;

namespace PuntoMarket.Ventas.Tests.Aplicacion;

public class RelojSistemaTests
{
    [Fact]
    public void El_reloj_del_sistema_entrega_la_hora_en_utc()
    {
        var ahora = new RelojSistema().Ahora;

        Assert.Equal(DateTimeKind.Utc, ahora.Kind);
    }

    [Fact]
    public void El_reloj_del_sistema_entrega_la_hora_actual()
    {
        var antes = DateTime.UtcNow;

        var ahora = new RelojSistema().Ahora;

        Assert.InRange(ahora, antes.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
    }

    [Fact]
    public void Las_routing_keys_son_las_que_acepta_el_publicador()
    {
        Assert.Equal("venta.creada", RoutingKeysDeVentas.VentaCreada);
        Assert.Equal("venta.confirmada", RoutingKeysDeVentas.VentaConfirmada);
        Assert.Equal("venta.anulada", RoutingKeysDeVentas.VentaAnulada);
    }
}
