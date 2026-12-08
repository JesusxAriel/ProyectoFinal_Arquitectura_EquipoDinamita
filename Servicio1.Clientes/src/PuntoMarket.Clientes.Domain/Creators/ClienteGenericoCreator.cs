using PuntoMarket.Clientes.Domain.Entities;

namespace PuntoMarket.Clientes.Domain.Creators;

public sealed class ClienteGenericoCreator : ClienteCreator
{
    public static readonly DatosCliente DatosPorDefecto =
        new(Cliente.NitCiGenerico, "Sin Nombre / Cliente Genérico", null, null);

    protected override bool PermiteNitGenerico => true;

    protected override Cliente InstanciarCliente(DatosCliente datosValidados, string idUsuario, DateTime ahoraUtc) =>
        Cliente.Nuevo(datosValidados with { NitCi = Cliente.NitCiGenerico }, idUsuario, ahoraUtc);
}
