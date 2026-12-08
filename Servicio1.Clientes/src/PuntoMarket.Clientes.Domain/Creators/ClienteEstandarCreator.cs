using PuntoMarket.Clientes.Domain.Entities;

namespace PuntoMarket.Clientes.Domain.Creators;

public sealed class ClienteEstandarCreator : ClienteCreator
{
    protected override bool PermiteNitGenerico => false;

    protected override Cliente InstanciarCliente(DatosCliente datosValidados, string idUsuario, DateTime ahoraUtc) =>
        Cliente.Nuevo(datosValidados, idUsuario, ahoraUtc);
}
