using Xunit;

namespace PuntoMarket.Ventas.Tests.Messaging.Integration;

[AttributeUsage(AttributeTargets.Method)]
public sealed class RabbitMqFactAttribute : FactAttribute
{
    public RabbitMqFactAttribute() => Skip = ConfiguracionRabbitMqPrueba.MotivoOmision;
}

[AttributeUsage(AttributeTargets.Method)]
public sealed class RabbitMqTheoryAttribute : TheoryAttribute
{
    public RabbitMqTheoryAttribute() => Skip = ConfiguracionRabbitMqPrueba.MotivoOmision;
}

[CollectionDefinition(Nombre, DisableParallelization = true)]
public sealed class ColeccionRabbitMqPrueba
{
    public const string Nombre = "RabbitMQ exclusivo de Ventas";
}

internal static class ConfiguracionRabbitMqPrueba
{
    // JSON solo en el entorno del testhost. Nunca se usan appsettings ni las variables habituales.
    public const string Variable = "VENTAS_TEST_RABBITMQ";
    public const string Broker = "puntomarket-ventas-rabbitmq-test";
    public static string? MotivoOmision => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable))
        ? "Configure VENTAS_TEST_RABBITMQ únicamente para el broker aislado y autorizado de Ventas."
        : null;
}
