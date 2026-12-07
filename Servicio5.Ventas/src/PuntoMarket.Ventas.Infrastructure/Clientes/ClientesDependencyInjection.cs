using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Ventas.Application.Ports;

namespace PuntoMarket.Ventas.Infrastructure.Clientes;

public static class ClientesDependencyInjection
{
    public static IServiceCollection AddVentasClientes(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        var baseUrl = configuration["Clientes:BaseUrl"];
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var baseUri)
            || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(baseUri.Host))
            throw new InvalidOperationException(
                "La configuración Clientes:BaseUrl debe ser una URL absoluta HTTP o HTTPS válida.");

        services.AddHttpContextAccessor();
        services.AddHttpClient<IClientesClient, ClientesHttpClient>(http =>
        {
            http.BaseAddress = baseUri;
            http.Timeout = TimeSpan.FromSeconds(5);
        });

        return services;
    }
}
