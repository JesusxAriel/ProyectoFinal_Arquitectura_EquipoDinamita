using Xunit;

namespace PuntoMarket.Ventas.Tests.Persistence.Integration;

[AttributeUsage(AttributeTargets.Method)]
public sealed class MySqlFactAttribute : FactAttribute
{
    public MySqlFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("VENTAS_TEST_MYSQL")))
            Skip = "Configure VENTAS_TEST_MYSQL con una conexión exclusivamente de pruebas para ejecutar contra MySQL real.";
    }
}
