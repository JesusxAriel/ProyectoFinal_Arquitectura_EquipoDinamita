namespace PuntoMarket.Reportes.Infrastructure.Messaging;

/// <summary>
/// Configuración de RabbitMQ. Variables de entorno de Docker: RabbitMQ__Host, RabbitMQ__User,
/// RabbitMQ__Password y RabbitMQ__Exchange. Las credenciales nunca van en archivos versionados.
/// </summary>
public sealed class RabbitMqOpciones
{
    public const string SectionName = "RabbitMQ";
    public const string ExchangePorDefecto = "saga.exchange";
    public const string ColaReportes = "reportes.queue";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 5672;
    public string User { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public string Exchange { get; set; } = ExchangePorDefecto;
    public string Queue { get; set; } = ColaReportes;

    /// <summary>Espera entre intentos de conexión al arrancar.</summary>
    public int ReconexionSegundos { get; set; } = 5;

    /// <summary>Espera antes de reencolar un mensaje que falló por algo temporal (MySQL caído, por ejemplo).</summary>
    public int ReintentoSegundos { get; set; } = 3;
}
