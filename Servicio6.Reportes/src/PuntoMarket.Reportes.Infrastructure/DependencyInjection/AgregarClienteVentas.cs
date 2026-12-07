using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http.Resilience;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Infrastructure.Ventas;

namespace PuntoMarket.Reportes.Infrastructure.DependencyInjection;

public static class AgregarClienteVentas
{
    public const string BaseUrlClave = "Ventas:BaseUrl";

    /// <summary>
    /// Registra el cliente HTTP hacia Ventas (variable Ventas__BaseUrl) con el manejador estándar de resiliencia.
    /// <paramref name="ajustarResiliencia"/> solo existe para que las pruebas acorten los tiempos.
    /// </summary>
    public static IServiceCollection AddReportesClienteVentas(this IServiceCollection services, IConfiguration configuration,
        Action<HttpStandardResilienceOptions>? ajustarResiliencia = null)
    {
        var baseUrl = configuration[BaseUrlClave];
        if (string.IsNullOrWhiteSpace(baseUrl) || !Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var direccion))
            throw new InvalidOperationException("Falta la dirección del servicio de Ventas (variable Ventas__BaseUrl, por ejemplo http://ventas-ms:8080).");

        services.AddHttpClient<IVentasClient, VentasHttpClient>(http => http.BaseAddress = direccion)
            .AddStandardResilienceHandler(opciones =>
            {
                ResilienciaVentas.Configurar(opciones);
                ajustarResiliencia?.Invoke(opciones);
            });
        return services;
    }
}
