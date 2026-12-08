using PuntoMarket.Ventas.Application.Ports.Comunes;

namespace PuntoMarket.Ventas.Application.Comunes;

public sealed class RelojSistema : IReloj
{
    public DateTime Ahora => DateTime.UtcNow;
}
