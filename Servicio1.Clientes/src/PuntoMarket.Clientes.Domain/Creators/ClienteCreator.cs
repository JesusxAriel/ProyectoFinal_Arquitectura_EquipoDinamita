using PuntoMarket.Clientes.Domain.Common;
using PuntoMarket.Clientes.Domain.Entities;
using PuntoMarket.Clientes.Domain.Validaciones;

namespace PuntoMarket.Clientes.Domain.Creators;

public abstract class ClienteCreator
{
    protected abstract bool PermiteNitGenerico { get; }

    public Result<Cliente> Crear(DatosCliente datos, string idUsuario, DateTime ahoraUtc)
    {
        var validado = ClienteValidador.Validar(datos, PermiteNitGenerico);
        if (validado.IsFailure) return Result.Failure<Cliente>(validado.Error);

        return Result.Success(InstanciarCliente(validado.Value, idUsuario, ahoraUtc));
    }

    protected abstract Cliente InstanciarCliente(DatosCliente datosValidados, string idUsuario, DateTime ahoraUtc);
}
