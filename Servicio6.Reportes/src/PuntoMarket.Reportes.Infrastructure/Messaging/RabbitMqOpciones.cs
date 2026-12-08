namespace PuntoMarket.Reportes.Infrastructure.Messaging;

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

    public int ReconexionSegundos { get; set; } = 5;

    public int ReintentoSegundos { get; set; } = 3;
}
