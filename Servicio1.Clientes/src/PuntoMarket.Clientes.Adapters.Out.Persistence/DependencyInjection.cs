using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using PuntoMarket.Clientes.Adapters.Out.Persistence.Initialization;
using PuntoMarket.Clientes.Adapters.Out.Persistence.Repositories;
using PuntoMarket.Clientes.Application.Ports.Out;

namespace PuntoMarket.Clientes.Adapters.Out.Persistence;

public static class DependencyInjection
{
    public const string ConnectionStringName = "MySqlConnection";

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var cadena = configuration.GetConnectionString(ConnectionStringName);
        if (string.IsNullOrWhiteSpace(cadena))
            throw new InvalidOperationException(
                $"Falta la cadena de conexión 'ConnectionStrings:{ConnectionStringName}' (variable ConnectionStrings__{ConnectionStringName}).");

        services.Configure<ClientesDbOptions>(configuration.GetSection(ClientesDbOptions.SectionName));
        services.AddSingleton(_ => new MySqlDataSource(cadena));

        services.AddScoped<IClienteRepository, MySqlClienteRepository>();
        services.AddHostedService<ClientesDatabaseInitializer>();
        return services;
    }
}
