using Xunit;

namespace PuntoMarket.Reportes.Tests.MySql;

/// <summary>
/// Pruebas contra un MySQL real. Se ejecutan solo si la variable de entorno REPORTES_TEST_MYSQL trae una
/// cadena de conexión SIN base de datos (por ejemplo "Server=127.0.0.1;Port=3306;User ID=...;Password=...").
/// Cada prueba crea y borra su propia base, así que nunca toca datos existentes.
/// </summary>
public sealed class FactSiHayMySqlAttribute : FactAttribute
{
    public const string Variable = "REPORTES_TEST_MYSQL";

    public FactSiHayMySqlAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Defina {Variable} para ejecutar las pruebas contra MySQL real.";
    }
}
