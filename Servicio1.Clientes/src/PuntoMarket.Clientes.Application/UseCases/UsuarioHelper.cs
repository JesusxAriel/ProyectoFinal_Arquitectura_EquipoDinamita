using PuntoMarket.Clientes.Application.Ports.Out;
using PuntoMarket.Clientes.Domain.Common;
using PuntoMarket.Clientes.Domain.Errors;

namespace PuntoMarket.Clientes.Application.UseCases;

internal static class UsuarioHelper
{
    public static Result<string> ObtenerUsuario(ICurrentUser usuarioActual) =>
        string.IsNullOrWhiteSpace(usuarioActual.UserId)
            ? Result.Failure<string>(ClienteErrors.UsuarioNoIdentificado)
            : Result.Success(usuarioActual.UserId!);
}
