using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Proveedores.Application.Abstractions;
using Proveedores.Infrastructure.Integrations;
using Proveedores.Infrastructure.Mongo;

namespace Proveedores.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<MongoSettings>(configuration.GetSection(MongoSettings.SectionName));
        services.Configure<ProductosApiSettings>(configuration.GetSection(ProductosApiSettings.SectionName));

        services.AddSingleton<IMongoClient>(sp =>
            new MongoClient(sp.GetRequiredService<IOptions<MongoSettings>>().Value.ConnectionString));

        services.AddSingleton<IMongoDatabase>(sp =>
            sp.GetRequiredService<IMongoClient>().GetDatabase(sp.GetRequiredService<IOptions<MongoSettings>>().Value.DatabaseName));

        services.AddSingleton<IMongoCollection<ProveedorDocument>>(sp =>
            sp.GetRequiredService<IMongoDatabase>().GetCollection<ProveedorDocument>(
                sp.GetRequiredService<IOptions<MongoSettings>>().Value.ProveedoresCollection));

        services.AddScoped<IProveedorRepository, MongoProveedorRepository>();

        services.AddHttpClient<IProductoApiClient, ProductoApiAdapter>((sp, client) =>
        {
            var s = sp.GetRequiredService<IOptions<ProductosApiSettings>>().Value;
            if (s.Enabled && Uri.TryCreate(s.BaseUrl, UriKind.Absolute, out var baseUri))
                client.BaseAddress = baseUri;
            client.Timeout = TimeSpan.FromSeconds(Math.Max(1, s.TimeoutSegundos));
        });

        services.AddHostedService<MongoStartupInitializer>();
        return services;
    }
}
