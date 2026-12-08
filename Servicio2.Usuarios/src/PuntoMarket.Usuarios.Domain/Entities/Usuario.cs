namespace PuntoMarket.Usuarios.Domain.Entities;

public sealed class Usuario
{
    public const int LongitudMaximaUsername = 50;
    public const int LongitudMaximaNombres = 100;
    public const int LongitudMaximaApellido = 60;
    public const int LongitudMaximaCorreo = 150;
    public const int LongitudMaximaResponsable = 50;

    private const int SinAsignar = 0;
    private const string CampoNombres = "El nombre";
    private const string CampoApellidoPaterno = "El apellido paterno";
    private const string CampoApellidoMaterno = "El apellido materno";
    private const string CampoCorreo = "El correo";
    private const string CampoRol = "El rol";
    private const string CampoUsername = "El nombre de usuario";
    private const string CampoResponsable = "El usuario responsable del cambio";

    private Usuario(
        int id,
        string username,
        string correo,
        string nombres,
        string apellidoPaterno,
        string? apellidoMaterno,
        int rolId,
        bool activo,
        bool debeCambiarPassword,
        string usuarioCreacion,
        DateTime fechaCreacion,
        string? usuarioModificacion,
        DateTime? fechaModificacion)
    {
        Id = id;
        Username = username;
        Correo = correo;
        Nombres = nombres;
        ApellidoPaterno = apellidoPaterno;
        ApellidoMaterno = apellidoMaterno;
        RolId = rolId;
        Activo = activo;
        DebeCambiarPassword = debeCambiarPassword;
        UsuarioCreacion = usuarioCreacion;
        FechaCreacion = fechaCreacion;
        UsuarioModificacion = usuarioModificacion;
        FechaModificacion = fechaModificacion;
    }

    public int Id { get; }

    public string Username { get; }

    public string Correo { get; private set; }

    public string Nombres { get; private set; }

    public string ApellidoPaterno { get; private set; }

    public string? ApellidoMaterno { get; private set; }

    public string Apellidos => Texto.NormalizarEspacios($"{ApellidoPaterno} {ApellidoMaterno}");

    public string NombreCompleto => Texto.NormalizarEspacios($"{Nombres} {ApellidoPaterno} {ApellidoMaterno}");

    public int RolId { get; private set; }

    public bool Activo { get; private set; }

    public bool DebeCambiarPassword { get; private set; }

    public string UsuarioCreacion { get; }

    public DateTime FechaCreacion { get; }

    public string? UsuarioModificacion { get; private set; }

    public DateTime? FechaModificacion { get; private set; }

    public static Result<Usuario> Crear(
        string? nombres,
        string? apellidoPaterno,
        string? apellidoMaterno,
        string? correo,
        int rolId,
        string? username,
        string? usuarioCreacion,
        DateTime ahora)
    {
        var validacion = Validaciones.PrimerError(
            ValidarUsername(username),
            ValidarResponsable(usuarioCreacion),
            ValidarDatos(nombres, apellidoPaterno, apellidoMaterno, correo, rolId));

        if (validacion.IsFail)
            return Result<Usuario>.Fail(validacion.Error);

        return Result<Usuario>.Ok(new Usuario(
            SinAsignar,
            NormalizarUsername(username),
            NormalizarCorreo(correo),
            Texto.NormalizarEspacios(nombres),
            Texto.NormalizarEspacios(apellidoPaterno),
            NormalizarOpcional(apellidoMaterno),
            rolId,
            activo: true,
            debeCambiarPassword: true,
            Texto.NormalizarEspacios(usuarioCreacion),
            ahora,
            usuarioModificacion: null,
            fechaModificacion: null));
    }

    public static Usuario Reconstruir(
        int id,
        string username,
        string correo,
        string nombres,
        string apellidoPaterno,
        string? apellidoMaterno,
        int rolId,
        bool activo,
        bool debeCambiarPassword,
        string usuarioCreacion,
        DateTime fechaCreacion,
        string? usuarioModificacion,
        DateTime? fechaModificacion) =>
        new(id, username, correo, nombres, apellidoPaterno, apellidoMaterno, rolId, activo, debeCambiarPassword,
            usuarioCreacion, fechaCreacion, usuarioModificacion, fechaModificacion);

    public Usuario ConIdAsignado(int id) =>
        new(id, Username, Correo, Nombres, ApellidoPaterno, ApellidoMaterno, RolId, Activo, DebeCambiarPassword,
            UsuarioCreacion, FechaCreacion, UsuarioModificacion, FechaModificacion);

    public Result Actualizar(
        string? nombres,
        string? apellidoPaterno,
        string? apellidoMaterno,
        string? correo,
        int rolId,
        string? usuarioModificacion,
        DateTime ahora)
    {
        var validacion = Validaciones.PrimerError(
            ValidarResponsable(usuarioModificacion),
            ValidarDatos(nombres, apellidoPaterno, apellidoMaterno, correo, rolId));

        if (validacion.IsFail)
            return validacion;

        Nombres = Texto.NormalizarEspacios(nombres);
        ApellidoPaterno = Texto.NormalizarEspacios(apellidoPaterno);
        ApellidoMaterno = NormalizarOpcional(apellidoMaterno);
        Correo = NormalizarCorreo(correo);
        RolId = rolId;
        RegistrarModificacion(usuarioModificacion, ahora);

        return Result.Ok();
    }

    public Result CambiarEstado(bool activo, string? usuarioModificacion, DateTime ahora)
    {
        var validacion = ValidarResponsable(usuarioModificacion);
        if (validacion.IsFail)
            return validacion;

        if (Activo == activo)
            return Result.Fail($"El usuario ya se encuentra {EnPalabras(activo)}.");

        Activo = activo;
        RegistrarModificacion(usuarioModificacion, ahora);

        return Result.Ok();
    }

    public Result PasswordCambiada(string? usuarioModificacion, DateTime ahora)
    {
        var validacion = ValidarResponsable(usuarioModificacion);
        if (validacion.IsFail)
            return validacion;

        DebeCambiarPassword = false;
        RegistrarModificacion(usuarioModificacion, ahora);

        return Result.Ok();
    }

    public Result AccesoRestablecido(string? usuarioModificacion, DateTime ahora)
    {
        var validacion = ValidarResponsable(usuarioModificacion);
        if (validacion.IsFail)
            return validacion;

        DebeCambiarPassword = true;
        RegistrarModificacion(usuarioModificacion, ahora);

        return Result.Ok();
    }

    private void RegistrarModificacion(string? usuarioModificacion, DateTime ahora)
    {
        UsuarioModificacion = Texto.NormalizarEspacios(usuarioModificacion);
        FechaModificacion = ahora;
    }

    private static Result ValidarDatos(
        string? nombres,
        string? apellidoPaterno,
        string? apellidoMaterno,
        string? correo,
        int rolId) =>
        Validaciones.PrimerError(
            Validaciones.NoVacio(nombres, CampoNombres),
            Validaciones.NombrePersona(nombres, CampoNombres),
            Validaciones.LongitudMaxima(nombres, LongitudMaximaNombres, CampoNombres),
            Validaciones.NoVacio(apellidoPaterno, CampoApellidoPaterno),
            Validaciones.NombrePersona(apellidoPaterno, CampoApellidoPaterno),
            Validaciones.LongitudMaxima(apellidoPaterno, LongitudMaximaApellido, CampoApellidoPaterno),
            Validaciones.NombrePersona(apellidoMaterno, CampoApellidoMaterno),
            Validaciones.LongitudMaxima(apellidoMaterno, LongitudMaximaApellido, CampoApellidoMaterno),
            Validaciones.NoVacio(correo, CampoCorreo),
            Validaciones.LongitudMaxima(correo, LongitudMaximaCorreo, CampoCorreo),
            Validaciones.Correo(correo, CampoCorreo),
            Validaciones.Positivo(rolId, CampoRol));

    private static Result ValidarUsername(string? username) =>
        Validaciones.PrimerError(
            Validaciones.NoVacio(username, CampoUsername),
            Validaciones.SinEspaciosNiCaracteresDeControl(username, CampoUsername),
            Validaciones.LongitudMaxima(NormalizarUsername(username), LongitudMaximaUsername, CampoUsername));

    private static Result ValidarResponsable(string? responsable) =>
        Validaciones.PrimerError(
            Validaciones.NoVacio(responsable, CampoResponsable),
            Validaciones.LongitudMaxima(responsable, LongitudMaximaResponsable, CampoResponsable));

    private static string NormalizarUsername(string? username) => (username ?? "").Trim();

    private static string? NormalizarOpcional(string? valor)
    {
        var normalizado = Texto.NormalizarEspacios(valor);
        return normalizado.Length == 0 ? null : normalizado;
    }

    private static string NormalizarCorreo(string? correo) =>
        Texto.NormalizarEspacios(correo).ToLowerInvariant();

    private static string EnPalabras(bool activo) => activo ? "activo" : "inactivo";
}
