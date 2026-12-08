using PuntoMarket.Usuarios.Domain;
using PuntoMarket.Usuarios.Domain.Entities;
using Xunit;

namespace PuntoMarket.Usuarios.Tests.Domain;

public class UsuarioTests
{
    private static readonly DateTime Ahora = new(2026, 11, 19, 15, 30, 0, DateTimeKind.Utc);
    private const string Responsable = "admin";
    private const int RolCajero = 2;

    private static Result<Usuario> CrearValido() =>
        Usuario.Crear("Juan Carlos", "Pérez", "Rojas", "Juan@Correo.com", RolCajero, "jperez", Responsable, Ahora);

    [Fact]
    public void Crear_con_datos_validos_normaliza_y_deja_el_usuario_pendiente_de_cambiar_password()
    {
        var resultado = CrearValido();

        Assert.True(resultado.IsOk);
        var usuario = resultado.Value;
        Assert.Equal("jperez", usuario.Username);
        Assert.Equal("Juan Carlos Pérez Rojas", usuario.NombreCompleto);
        Assert.Equal("juan@correo.com", usuario.Correo);
        Assert.Equal(RolCajero, usuario.RolId);
        Assert.True(usuario.Activo);
        Assert.True(usuario.DebeCambiarPassword);
        Assert.Equal(Responsable, usuario.UsuarioCreacion);
        Assert.Equal(Ahora, usuario.FechaCreacion);
        Assert.Null(usuario.UsuarioModificacion);
        Assert.Null(usuario.FechaModificacion);
    }

    [Theory]
    [InlineData(null, "Pérez", "Rojas", "juan@correo.com", RolCajero, "jperez")]
    [InlineData("Juan", "   ", "Rojas", "juan@correo.com", RolCajero, "jperez")]
    [InlineData("Juan", null, null, "juan@correo.com", RolCajero, "jperez")]
    [InlineData("Juan", "Pérez", "Ro\tjas", "juan@correo.com", RolCajero, "jperez")]
    [InlineData("Juan", "Pérez", "Rojas", "juan@correo", RolCajero, "jperez")]
    [InlineData("Juan", "Pérez", "Rojas", "juan@correo.com", 0, "jperez")]
    [InlineData("Juan", "Pérez", "Rojas", "juan@correo.com", RolCajero, "")]
    public void Crear_con_datos_invalidos_no_construye_el_objeto(
        string? nombres, string? paterno, string? materno, string? correo, int rolId, string? username)
    {
        var resultado = Usuario.Crear(nombres, paterno, materno, correo, rolId, username, Responsable, Ahora);

        Assert.True(resultado.IsFail);
        Assert.Null(resultado.Value);
        Assert.NotEmpty(resultado.Error);
    }

    [Fact]
    public void Crear_sin_responsable_de_auditoria_falla()
    {
        var resultado = Usuario.Crear(
            "Juan", "Pérez", "Rojas", "juan@correo.com", RolCajero, "jperez", "   ", Ahora);

        Assert.True(resultado.IsFail);
    }

    [Fact]
    public void Crear_rechaza_username_con_espacio_interno()
    {
        var resultado = Usuario.Crear(
            "Juan", "Pérez", null, "juan@correo.com", RolCajero, "juan perez", Responsable, Ahora);

        Assert.True(resultado.IsFail);
        Assert.Equal(
            "El nombre de usuario no puede contener espacios ni caracteres no permitidos.",
            resultado.Error);
    }

    [Fact]
    public void Crear_recorta_espacios_exteriores_del_username()
    {
        var resultado = Usuario.Crear(
            "Juan", "Pérez", null, "juan@correo.com", RolCajero, "  jperez  ", Responsable, Ahora);

        Assert.True(resultado.IsOk);
        Assert.Equal("jperez", resultado.Value.Username);
    }

    [Fact]
    public void Crear_rechaza_username_con_caracter_de_control()
    {
        var resultado = Usuario.Crear(
            "Juan", "Pérez", null, "juan@correo.com", RolCajero, "j\u0001perez", Responsable, Ahora);

        Assert.True(resultado.IsFail);
        Assert.Equal(
            "El nombre de usuario no puede contener espacios ni caracteres no permitidos.",
            resultado.Error);
    }

    [Fact]
    public void Crear_rechaza_username_mas_largo_que_la_columna()
    {
        var resultado = Usuario.Crear(
            "Juan", "Pérez", null, "juan@correo.com", RolCajero,
            new string('a', Usuario.LongitudMaximaUsername + 1), Responsable, Ahora);

        Assert.True(resultado.IsFail);
    }

    [Fact]
    public void Actualizar_no_cambia_el_username()
    {
        var usuario = CrearValido().Value;

        var resultado = usuario.Actualizar(
            "Juana", "Pérez", "Soto", "juana@correo.com", RolCajero, Responsable, Ahora);

        Assert.True(resultado.IsOk);
        Assert.Equal("jperez", usuario.Username);
    }

    [Fact]
    public void Crear_rechaza_nombres_mas_largos_que_la_columna()
    {
        var resultado = Usuario.Crear(
            new string('a', Usuario.LongitudMaximaNombres + 1), "Pérez", null,
            "juan@correo.com", RolCajero, "jperez", Responsable, Ahora);

        Assert.True(resultado.IsFail);
    }

    [Fact]
    public void Crear_rechaza_un_apellido_paterno_mas_largo_que_la_columna()
    {
        var resultado = Usuario.Crear(
            "Juan", new string('a', Usuario.LongitudMaximaApellido + 1), null,
            "juan@correo.com", RolCajero, "jperez", Responsable, Ahora);

        Assert.True(resultado.IsFail);
    }

    [Fact]
    public void Crear_rechaza_un_apellido_materno_mas_largo_que_la_columna()
    {
        var resultado = Usuario.Crear(
            "Juan", "Pérez", new string('a', Usuario.LongitudMaximaApellido + 1),
            "juan@correo.com", RolCajero, "jperez", Responsable, Ahora);

        Assert.True(resultado.IsFail);
    }

    [Fact]
    public void Crear_rechaza_nombre_y_apellidos_de_mil_caracteres()
    {
        var valor = new string('a', 1000);

        Assert.True(Usuario.Crear(
            valor, "Pérez", null, "juan@correo.com", RolCajero, "jperez", Responsable, Ahora).IsFail);
        Assert.True(Usuario.Crear(
            "Juan", valor, null, "juan@correo.com", RolCajero, "jperez", Responsable, Ahora).IsFail);
        Assert.True(Usuario.Crear(
            "Juan", "Pérez", valor, "juan@correo.com", RolCajero, "jperez", Responsable, Ahora).IsFail);
    }

    [Fact]
    public void Crear_rechaza_correo_de_mil_caracteres_por_limite_de_columna()
    {
        var resultado = Usuario.Crear(
            "Juan", "Pérez", null, new string('a', 1000), RolCajero, "jperez", Responsable, Ahora);

        Assert.True(resultado.IsFail);
        Assert.Equal("El correo admite hasta 150 caracteres.", resultado.Error);
    }

    [Fact]
    public void Crear_y_actualizar_rechazan_responsable_mas_largo_que_la_columna()
    {
        var responsableLargo = new string('a', Usuario.LongitudMaximaResponsable + 1);
        var creacion = Usuario.Crear(
            "Juan", "Pérez", null, "juan@correo.com", RolCajero, "jperez", responsableLargo, Ahora);

        Assert.True(creacion.IsFail);
        Assert.Equal("El usuario responsable del cambio admite hasta 50 caracteres.", creacion.Error);

        var usuario = CrearValido().Value;
        var actualizacion = usuario.Actualizar(
            "Juana", "Pérez", "Soto", "juana@correo.com", RolCajero, responsableLargo, Ahora);

        Assert.True(actualizacion.IsFail);
        Assert.Equal("El usuario responsable del cambio admite hasta 50 caracteres.", actualizacion.Error);
        Assert.Equal("Juan Carlos Pérez Rojas", usuario.NombreCompleto);
    }

    [Theory]
    [InlineData("<script>")]
    [InlineData("<")]
    [InlineData(">")]
    [InlineData("Ana😀")]
    [InlineData("Ana1")]
    [InlineData("Ana\u0001")]
    public void Crear_y_actualizar_rechazan_caracteres_no_permitidos_en_nombres_y_apellidos(string valor)
    {
        foreach (var campo in new[] { "nombres", "paterno", "materno" })
        {
            Assert.True(CrearConCampo(campo, valor).IsFail);

            var usuario = CrearValido().Value;
            Assert.True(ActualizarConCampo(usuario, campo, valor).IsFail);
            Assert.Equal("Juan Carlos Pérez Rojas", usuario.NombreCompleto);
        }
    }

    [Theory]
    [InlineData("nombres", "...")]
    [InlineData("paterno", "...")]
    [InlineData("materno", "---")]
    [InlineData("nombres", "-")]
    [InlineData("nombres", "'")]
    [InlineData("paterno", "-")]
    [InlineData("paterno", "'")]
    [InlineData("materno", "-")]
    [InlineData("materno", "'")]
    public void Crear_y_actualizar_rechazan_nombres_y_apellidos_sin_letras(string campo, string valor)
    {
        var mensaje = campo switch
        {
            "nombres" => "El nombre debe contener al menos una letra.",
            "paterno" => "El apellido paterno debe contener al menos una letra.",
            _ => "El apellido materno debe contener al menos una letra."
        };
        var creacion = CrearConCampo(campo, valor);
        var usuario = CrearValido().Value;
        var actualizacion = ActualizarConCampo(usuario, campo, valor);

        Assert.True(
            creacion.IsFail && actualizacion.IsFail,
            $"Crear rechazó: {creacion.IsFail}; Actualizar rechazó: {actualizacion.IsFail}.");
        Assert.Equal(mensaje, creacion.Error);
        Assert.Equal(mensaje, actualizacion.Error);
        Assert.Equal("Juan Carlos Pérez Rojas", usuario.NombreCompleto);
    }

    [Theory]
    [InlineData("María José")]
    [InlineData("Ñandú")]
    [InlineData("D'Angelo")]
    [InlineData("O’Brien")]
    [InlineData("Pérez-Gómez")]
    [InlineData("Jr.")]
    public void Crear_y_actualizar_aceptan_nombres_y_apellidos_legitimos(string valor)
    {
        foreach (var campo in new[] { "nombres", "paterno", "materno" })
        {
            Assert.True(CrearConCampo(campo, valor).IsOk);

            var usuario = CrearValido().Value;
            Assert.True(ActualizarConCampo(usuario, campo, valor).IsOk);
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_sin_apellido_materno_lo_deja_vacio_y_no_agrega_espacios(string? materno)
    {
        var resultado = Usuario.Crear(
            "Juan Carlos", "Pérez", materno, "juan@correo.com", RolCajero, "jperez", Responsable, Ahora);

        Assert.True(resultado.IsOk);
        Assert.Null(resultado.Value.ApellidoMaterno);
        Assert.Equal("Pérez", resultado.Value.Apellidos);
        Assert.Equal("Juan Carlos Pérez", resultado.Value.NombreCompleto);
    }

    [Fact]
    public void Crear_compone_apellidos_y_nombre_completo_con_ambos_apellidos()
    {
        var usuario = CrearValido().Value;

        Assert.Equal("Juan Carlos", usuario.Nombres);
        Assert.Equal("Pérez", usuario.ApellidoPaterno);
        Assert.Equal("Rojas", usuario.ApellidoMaterno);
        Assert.Equal("Pérez Rojas", usuario.Apellidos);
    }

    [Fact]
    public void Crear_normaliza_los_espacios_de_cada_campo()
    {
        var resultado = Usuario.Crear(
            "  Juan   Pérez  ", "  López ", "  Rojas  ", "juan@correo.com", RolCajero, "jperez", Responsable, Ahora);

        Assert.Equal("Juan Pérez", resultado.Value.Nombres);
        Assert.Equal("Juan Pérez López Rojas", resultado.Value.NombreCompleto);
    }

    [Fact]
    public void ConIdAsignado_conserva_los_datos_y_agrega_el_id()
    {
        var usuario = CrearValido().Value.ConIdAsignado(9);

        Assert.Equal(9, usuario.Id);
        Assert.Equal("jperez", usuario.Username);
        Assert.Equal("juan@correo.com", usuario.Correo);
    }

    [Fact]
    public void Actualizar_cambia_los_datos_y_registra_la_auditoria()
    {
        var usuario = CrearValido().Value;
        var despues = Ahora.AddHours(1);

        var resultado = usuario.Actualizar(
            "Juana", "Pérez", "Soto", "Juana@Correo.com", RolCajero, "ale", despues);

        Assert.True(resultado.IsOk);
        Assert.Equal("Juana Pérez Soto", usuario.NombreCompleto);
        Assert.Equal("juana@correo.com", usuario.Correo);
        Assert.Equal("ale", usuario.UsuarioModificacion);
        Assert.Equal(despues, usuario.FechaModificacion);
    }

    [Fact]
    public void Actualizar_puede_quitar_el_apellido_materno()
    {
        var usuario = CrearValido().Value;

        var resultado = usuario.Actualizar(
            "Juan Carlos", "Pérez", null, "juan@correo.com", RolCajero, "ale", Ahora);

        Assert.True(resultado.IsOk);
        Assert.Null(usuario.ApellidoMaterno);
        Assert.Equal("Juan Carlos Pérez", usuario.NombreCompleto);
    }

    [Fact]
    public void Actualizar_exige_apellido_paterno()
    {
        var usuario = CrearValido().Value;

        var resultado = usuario.Actualizar(
            "Juan Carlos", "  ", "Rojas", "juan@correo.com", RolCajero, "ale", Ahora);

        Assert.True(resultado.IsFail);
        Assert.Equal("Pérez", usuario.ApellidoPaterno);
    }

    [Fact]
    public void Actualizar_con_datos_invalidos_no_modifica_el_usuario()
    {
        var usuario = CrearValido().Value;

        var resultado = usuario.Actualizar("Juana", "Pérez", "Soto", "sin-arroba", RolCajero, "ale", Ahora);

        Assert.True(resultado.IsFail);
        Assert.Equal("Juan Carlos Pérez Rojas", usuario.NombreCompleto);
        Assert.Null(usuario.UsuarioModificacion);
    }

    [Fact]
    public void CambiarEstado_da_de_baja_y_registra_la_auditoria()
    {
        var usuario = CrearValido().Value;

        var resultado = usuario.CambiarEstado(false, "ale", Ahora);

        Assert.True(resultado.IsOk);
        Assert.False(usuario.Activo);
        Assert.Equal("ale", usuario.UsuarioModificacion);
    }

    [Fact]
    public void CambiarEstado_al_mismo_estado_falla_sin_tocar_la_auditoria()
    {
        var usuario = CrearValido().Value;

        var resultado = usuario.CambiarEstado(true, "ale", Ahora);

        Assert.True(resultado.IsFail);
        Assert.Equal("El usuario ya se encuentra activo.", resultado.Error);
        Assert.Null(usuario.UsuarioModificacion);
    }

    [Fact]
    public void PasswordCambiada_libera_el_cambio_obligatorio()
    {
        var usuario = CrearValido().Value;

        var resultado = usuario.PasswordCambiada("jperez", Ahora);

        Assert.True(resultado.IsOk);
        Assert.False(usuario.DebeCambiarPassword);
        Assert.Equal("jperez", usuario.UsuarioModificacion);
    }

    [Fact]
    public void AccesoRestablecido_exige_el_cambio_de_password_y_registra_la_auditoria()
    {
        var usuario = Usuario.Reconstruir(
            4, "jperez", "juan@correo.com", "Juan", "Pérez", null, RolCajero,
            activo: true, debeCambiarPassword: false, "admin", Ahora, null, null);

        var resultado = usuario.AccesoRestablecido("admin", Ahora.AddDays(1));

        Assert.True(resultado.IsOk);
        Assert.True(usuario.DebeCambiarPassword);
        Assert.Equal("admin", usuario.UsuarioModificacion);
        Assert.Equal(Ahora.AddDays(1), usuario.FechaModificacion);
    }

    [Fact]
    public void AccesoRestablecido_rechaza_un_responsable_vacio()
    {
        var usuario = Usuario.Reconstruir(
            4, "jperez", "juan@correo.com", "Juan", "Pérez", null, RolCajero,
            activo: true, debeCambiarPassword: false, "admin", Ahora, null, null);

        var resultado = usuario.AccesoRestablecido(" ", Ahora);

        Assert.True(resultado.IsFail);
        Assert.False(usuario.DebeCambiarPassword);
    }

    [Fact]
    public void Reconstruir_devuelve_el_usuario_tal_como_esta_en_la_base()
    {
        var usuario = Usuario.Reconstruir(
            4, "jperez", "juan@correo.com", "Juan", "Pérez", null, RolCajero,
            activo: false, debeCambiarPassword: false, "admin", Ahora, "ale", Ahora.AddDays(1));

        Assert.Equal(4, usuario.Id);
        Assert.False(usuario.Activo);
        Assert.False(usuario.DebeCambiarPassword);
        Assert.Equal("ale", usuario.UsuarioModificacion);
        Assert.Equal(Ahora.AddDays(1), usuario.FechaModificacion);
    }

    private static Result<Usuario> CrearConCampo(string campo, string valor) =>
        Usuario.Crear(
            campo == "nombres" ? valor : "Juan",
            campo == "paterno" ? valor : "Pérez",
            campo == "materno" ? valor : "Rojas",
            "juan@correo.com", RolCajero, "jperez", Responsable, Ahora);

    private static Result ActualizarConCampo(Usuario usuario, string campo, string valor) =>
        usuario.Actualizar(
            campo == "nombres" ? valor : "Juan",
            campo == "paterno" ? valor : "Pérez",
            campo == "materno" ? valor : "Rojas",
            "juan@correo.com", RolCajero, Responsable, Ahora);
}
