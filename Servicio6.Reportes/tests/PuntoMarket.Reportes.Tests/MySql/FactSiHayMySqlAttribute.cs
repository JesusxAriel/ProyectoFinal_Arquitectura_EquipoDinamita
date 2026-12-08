using Xunit;

namespace PuntoMarket.Reportes.Tests.MySql;

public sealed class FactSiHayMySqlAttribute : FactAttribute
{
    public const string Variable = "REPORTES_TEST_MYSQL";

    public FactSiHayMySqlAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Defina {Variable} para ejecutar las pruebas contra MySQL real.";
    }
}
