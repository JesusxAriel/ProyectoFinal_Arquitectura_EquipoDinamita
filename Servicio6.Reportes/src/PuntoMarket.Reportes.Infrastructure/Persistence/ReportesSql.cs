using System.Reflection;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

internal static class ReportesSql
{
    public const string RecursoMigracionInicial = "Migrations.001_reportes.sql";

    public static string LeerMigracionInicial() => LeerRecurso(RecursoMigracionInicial);

    internal static string LeerRecurso(string nombre)
    {
        using var flujo = typeof(ReportesSql).Assembly.GetManifestResourceStream(nombre)
            ?? throw new InvalidOperationException($"No se encontró el script incrustado '{nombre}'.");
        using var lector = new StreamReader(flujo);
        return lector.ReadToEnd();
    }
}
