using System.Security.Cryptography;
using System.Text;

namespace PuntoMarket.Ventas.Application.UseCases;

public static class IdentificadorDeMensaje
{
    private const int BytesDeGuid = 16;
    private const char Separador = ':';

    public static string Nuevo() => Guid.NewGuid().ToString();

    public static string Derivado(string mensajeIdOrigen, string proposito)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(mensajeIdOrigen);
        ArgumentException.ThrowIfNullOrWhiteSpace(proposito);

        var semilla = Encoding.UTF8.GetBytes($"{mensajeIdOrigen}{Separador}{proposito}");
        var huella = SHA256.HashData(semilla);

        return new Guid(huella.AsSpan(0, BytesDeGuid)).ToString();
    }
}
