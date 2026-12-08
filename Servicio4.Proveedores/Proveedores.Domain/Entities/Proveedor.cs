using Proveedores.Domain.Common;
using Proveedores.Domain.Errors;

namespace Proveedores.Domain.Entities;

public sealed class Proveedor
{
    public const int NombreMaxLength = 150;
    public const int NumeroMaxLength = 20;
    public const int CorreoMaxLength = 150;

    internal Proveedor(DatosProveedorValidados datos, string idUsuarioAdmin, DateTime fechaCreacionUtc)
    {
        Id = string.Empty;
        NombreEmpresa = datos.NombreEmpresa;
        NumeroEmpresa = datos.NumeroEmpresa;
        CorreoReferencia = datos.CorreoReferencia;
        EsAutogestionado = datos.EsAutogestionado;
        EstaActivo = true;
        IdUsuarioAdmin = idUsuarioAdmin;
        FechaCreacion = fechaCreacionUtc;
    }

    private Proveedor()
    {
        Id = string.Empty;
        NombreEmpresa = string.Empty;
        NumeroEmpresa = string.Empty;
        IdUsuarioAdmin = string.Empty;
    }

    public string Id { get; private set; }
    public long Version { get; private set; }

    public void ConfirmarEscritura() => Version = checked(Version + 1);
    public string NombreEmpresa { get; private set; }
    public string NumeroEmpresa { get; private set; }
    public string? CorreoReferencia { get; private set; }
    public bool EsAutogestionado { get; private set; }
    public bool EstaActivo { get; private set; }

    public string IdUsuarioAdmin { get; private set; }
    public string? IdUsuarioActualizacion { get; private set; }
    public DateTime FechaCreacion { get; private set; }
    public DateTime? FechaActualizacion { get; private set; }

    public string NombreNormalizado => NombreNormalizador.Normalizar(NombreEmpresa);

    public static Proveedor Rehidratar(
        string id, string nombreEmpresa, string numeroEmpresa, string? correoReferencia,
        bool esAutogestionado, bool estaActivo, string idUsuarioAdmin, string? idUsuarioActualizacion,
        DateTime fechaCreacion, DateTime? fechaActualizacion, long version = 0) =>
        new()
        {
            Id = id,
            Version = version,
            NombreEmpresa = nombreEmpresa,
            NumeroEmpresa = numeroEmpresa,
            CorreoReferencia = correoReferencia,
            EsAutogestionado = esAutogestionado,
            EstaActivo = estaActivo,
            IdUsuarioAdmin = idUsuarioAdmin,
            IdUsuarioActualizacion = idUsuarioActualizacion,
            FechaCreacion = fechaCreacion,
            FechaActualizacion = fechaActualizacion
        };

    public void AsignarIdentificador(string id)
    {
        if (string.IsNullOrWhiteSpace(id)) throw new ArgumentException("El identificador no puede estar vacío.", nameof(id));
        if (Id.Length != 0) throw new InvalidOperationException("El proveedor ya tiene identificador asignado.");
        Id = id;
    }

    public Result Actualizar(DatosProveedor datos, string idUsuario, DateTime ahoraUtc)
    {
        if (!EstaActivo) return Result.Failure(ProveedorErrors.EdicionDeInactivo);

        var validacion = ProveedorValidador.Validar(datos);
        if (validacion.IsFailure) return Result.Failure(validacion.Error);

        var v = validacion.Value;
        NombreEmpresa = v.NombreEmpresa;
        NumeroEmpresa = v.NumeroEmpresa;
        CorreoReferencia = v.CorreoReferencia;
        EsAutogestionado = v.EsAutogestionado;
        RegistrarAuditoria(idUsuario, ahoraUtc);
        return Result.Success();
    }

    public Result Desactivar(string idUsuario, DateTime ahoraUtc)
    {
        if (!EstaActivo) return Result.Failure(ProveedorErrors.YaDesactivado);
        EstaActivo = false;
        RegistrarAuditoria(idUsuario, ahoraUtc);
        return Result.Success();
    }

    public Result Reactivar(string idUsuario, DateTime ahoraUtc)
    {
        if (EstaActivo) return Result.Failure(ProveedorErrors.YaActivo);
        EstaActivo = true;
        RegistrarAuditoria(idUsuario, ahoraUtc);
        return Result.Success();
    }

    private void RegistrarAuditoria(string idUsuario, DateTime ahoraUtc)
    {
        IdUsuarioActualizacion = idUsuario;
        FechaActualizacion = ahoraUtc;
    }
}
