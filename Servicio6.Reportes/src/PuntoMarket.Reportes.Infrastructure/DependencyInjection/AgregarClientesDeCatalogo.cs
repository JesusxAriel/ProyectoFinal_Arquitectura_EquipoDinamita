using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Infrastructure.Clientes;
using PuntoMarket.Reportes.Infrastructure.Http;
using PuntoMarket.Reportes.Infrastructure.Productos;

namespace PuntoMarket.Reportes.Infrastructure.DependencyInjection;

public static class AgregarClientesDeCatalogo
{
    public const string ProductosBaseUrlClave = "Productos:BaseUrl";
    public const string ClientesBaseUrlClave = "Clientes:BaseUrl";

    public static IServiceCollection AddReportesClientesDeCatalogo(this IServiceCollection services, IConfiguration configuration)
    {
        var productos = LeerDireccion(configuration, ProductosBaseUrlClave);
        services.AddHttpClient<IProductosClient, ProductosHttpClient>(http => http.BaseAddress = productos)
            .AddStandardResilienceHandler(ResilienciaHttp.Configurar);

        var clientes = LeerDireccion(configuration, ClientesBaseUrlClave);
        services.AddHttpClient<IClientesClient, ClientesHttpClient>(http => http.BaseAddress = clientes)
            .AddStandardResilienceHandler(ResilienciaHttp.Configurar);
        return services;
    }

    private static Uri LeerDireccion(IConfiguration configuration, string clave)
    {
        var baseUrl = configuration[clave];
        if (string.IsNullOrWhiteSpace(baseUrl) || !Uri.TryCreate(baseUrl.TrimEnd('/') + "/", UriKind.Absolute, out var direccion))
            throw new InvalidOperationException($"Falta la dirección del servicio (variable {clave.Replace(":", "__")}).");

        return direccion;
    }
}
