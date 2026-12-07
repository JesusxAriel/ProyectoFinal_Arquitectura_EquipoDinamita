using System.Reflection;

namespace PuntoMarket.Reportes.Infrastructure.Persistence;

/// <summary>
/// Lee el script de creación de tablas (Servicio6.Reportes/Migrations/001_reportes.sql), que va
/// incrustado en el ensamblado para que viaje con la imagen de Docker.
/// </summary>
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
