using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;

namespace PuntoMarket.Productos.Adapters.In.Messaging;

public sealed class RabbitMqOpciones
{
    public const string ExchangeContractual = "saga.exchange";

    public string Host { get; }
    public string User { get; }
    public string Password { get; }
    public string Exchange { get; }

    public RabbitMqOpciones(IConfiguration configuracion)
    {
        ArgumentNullException.ThrowIfNull(configuracion);
        Host = LeerObligatorio(configuracion, "Host");
        if (Host != Host.Trim() || Uri.CheckHostName(Host) == UriHostNameType.Unknown)
            throw new InvalidOperationException("Configure RabbitMQ:Host con un nombre de host o una dirección IP válidos para la mensajería de Productos.");
        User = LeerObligatorio(configuracion, "User");
        Password = LeerObligatorio(configuracion, "Password");
        Exchange = LeerObligatorio(configuracion, "Exchange");
        if (Exchange != ExchangeContractual)
            throw new InvalidOperationException($"RabbitMQ:Exchange debe ser '{ExchangeContractual}'.");
    }

    internal ConnectionFactory CrearFabrica() => new()
    {
        HostName = Host,
        UserName = User,
        Password = Password,
        AutomaticRecoveryEnabled = false,
        RequestedConnectionTimeout = TimeSpan.FromSeconds(5),
        HandshakeContinuationTimeout = TimeSpan.FromSeconds(5),
        ContinuationTimeout = TimeSpan.FromSeconds(5),
        SocketReadTimeout = TimeSpan.FromSeconds(5),
        SocketWriteTimeout = TimeSpan.FromSeconds(5)
    };

    private static string LeerObligatorio(IConfiguration configuracion, string nombre)
    {
        var clave = $"RabbitMQ:{nombre}";
        var valor = configuracion[clave];
        if (string.IsNullOrWhiteSpace(valor))
            throw new InvalidOperationException($"Configure {clave} para la mensajería de Productos.");
        return valor;
    }
}
