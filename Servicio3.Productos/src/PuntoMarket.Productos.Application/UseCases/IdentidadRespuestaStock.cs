using System.Security.Cryptography;
using System.Text;

namespace PuntoMarket.Productos.Application.UseCases;

internal static class IdentidadRespuestaStock
{
    public static string Crear(string mensajeOriginal, string routingKey)
    {
        var original = Guid.Parse(mensajeOriginal);
        for (var intento = 0; ; intento++)
        {
            var nombre = FormattableString.Invariant($"PuntoMarket.Productos.RespuestaStock:v1:{original:D}:{routingKey}:{intento}");
            var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(nombre));
            bytes[6] = (byte)((bytes[6] & 0x0f) | 0x80);
            bytes[8] = (byte)((bytes[8] & 0x3f) | 0x80);
            var respuesta = new Guid(bytes.AsSpan(0, 16), bigEndian: true);
            if (respuesta != original && respuesta != Guid.Empty) return respuesta.ToString("D");
        }
    }
}
