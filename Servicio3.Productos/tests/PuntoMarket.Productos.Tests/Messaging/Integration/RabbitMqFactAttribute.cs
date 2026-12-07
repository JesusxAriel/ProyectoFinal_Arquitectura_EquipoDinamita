using Xunit;

namespace PuntoMarket.Productos.Tests.Messaging.Integration;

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
    public const string Nombre = "RabbitMQ exclusivo de Productos";
}

internal static class ConfiguracionRabbitMqPrueba
{
    // JSON solo en el entorno del testhost. Nunca se usan appsettings ni las variables habituales.
    public const string Variable = "PRODUCTOS_TEST_RABBITMQ";
    public const string Broker = "puntomarket-productos-rabbitmq-test";
    public static string? MotivoOmision => string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable))
        ? "Configure PRODUCTOS_TEST_RABBITMQ únicamente para el broker aislado y autorizado de Productos."
        : null;
}
