using Proveedores.Application.Abstractions;
using Proveedores.Domain.Common;
using Proveedores.Domain.Errors;

namespace Proveedores.Application.UseCases;

internal static class UsuarioHelper
{
    public static Result<string> ObtenerUsuario(ICurrentUser currentUser) =>
        string.IsNullOrWhiteSpace(currentUser.UserId)
            ? Result.Failure<string>(ProveedorErrors.UsuarioNoIdentificado)
            : Result.Success<string>(currentUser.UserId!);
}
