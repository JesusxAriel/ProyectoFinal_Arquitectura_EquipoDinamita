using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace PuntoMarket.Usuarios.Domain;

public static class Validaciones
{
    public const string MensajeCorreoInvalido = "Ingrese un correo válido, por ejemplo, nombre@dominio.com.";

    private static readonly Regex FormatoCorreo = new(
        @"^[A-Za-z0-9._%+\-]+@(?:[A-Za-z0-9](?:[A-Za-z0-9\-]*[A-Za-z0-9])?\.)+[A-Za-z]{2,}$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static Result NoVacio(string? valor, string campo) =>
        string.IsNullOrWhiteSpace(valor)
            ? Result.Fail($"{campo} es obligatorio.")
            : Result.Ok();

    public static Result LongitudMaxima(string? valor, int maximo, string campo) =>
        Texto.NormalizarEspacios(valor).Length > maximo
            ? Result.Fail($"{campo} admite hasta {maximo} caracteres.")
            : Result.Ok();

    public static Result SinCaracteresDeControl(string? valor, string campo) =>
        (valor ?? "").Any(char.IsControl)
            ? Result.Fail($"{campo} contiene caracteres no permitidos.")
            : Result.Ok();

    public static Result SinEspaciosNiCaracteresDeControl(string? valor, string campo)
    {
        var texto = valor ?? "";
        if (texto.Any(char.IsControl) || texto.Trim().Any(char.IsWhiteSpace))
            return Result.Fail($"{campo} no puede contener espacios ni caracteres no permitidos.");

        return Result.Ok();
    }

    public static Result NombrePersona(string? valor, string campo)
    {
        var control = SinCaracteresDeControl(valor, campo);
        if (control.IsFail)
            return control;

        if (string.IsNullOrWhiteSpace(valor))
            return Result.Ok();

        var contieneLetra = false;
        foreach (var caracter in (valor ?? "").EnumerateRunes())
        {
            var categoria = Rune.GetUnicodeCategory(caracter);
            contieneLetra |= Rune.IsLetter(caracter);
            if (categoria is UnicodeCategory.UppercaseLetter
                or UnicodeCategory.LowercaseLetter
                or UnicodeCategory.TitlecaseLetter
                or UnicodeCategory.ModifierLetter
                or UnicodeCategory.OtherLetter
                or UnicodeCategory.NonSpacingMark
                or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark
                or UnicodeCategory.SpaceSeparator
                || caracter.Value is '\'' or '\u2019' or '-' or '.')
            {
                continue;
            }

            return Result.Fail($"{campo} contiene caracteres no permitidos.");
        }

        return contieneLetra
            ? Result.Ok()
            : Result.Fail($"{campo} debe contener al menos una letra.");
    }

    public static Result Correo(string? valor, string campo) =>
        FormatoCorreo.IsMatch(Texto.NormalizarEspacios(valor))
            ? Result.Ok()
            : Result.Fail(MensajeCorreoInvalido);

    public static Result Positivo(int valor, string campo) =>
        valor <= 0
            ? Result.Fail($"{campo} es obligatorio.")
            : Result.Ok();

    public static Result PrimerError(params Result[] resultados)
    {
        foreach (var resultado in resultados)
        {
            if (resultado.IsFail)
                return resultado;
        }

        return Result.Ok();
    }
}
