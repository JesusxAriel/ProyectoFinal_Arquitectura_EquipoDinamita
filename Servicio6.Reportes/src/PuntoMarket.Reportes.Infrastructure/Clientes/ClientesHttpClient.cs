using Microsoft.Extensions.Logging;
using PuntoMarket.Reportes.Application.Ports;
using PuntoMarket.Reportes.Domain;
using PuntoMarket.Reportes.Infrastructure.Http;

namespace PuntoMarket.Reportes.Infrastructure.Clientes;

public sealed class ClientesHttpClient(
    HttpClient http, IAutorizacionActual autorizacion, ILogger<ClientesHttpClient> logger) : IClientesClient
{
    public const string MensajeNoDisponible =
        "No se pudo consultar el servicio de clientes: se muestran los nombres guardados en cada venta.";
    private const int TamanoPagina = 100;

    public async Task<Result<IReadOnlyDictionary<int, ClienteActual>>> ObtenerAsync(
        IReadOnlyCollection<int> clienteIds, CancellationToken ct)
    {
        var pendientes = clienteIds.ToHashSet();
        var clientes = new Dictionary<int, ClienteActual>();
        for (var pagina = 1; pendientes.Count > 0; pagina++)
        {
            var recibida = await ConsultaAutorizada.ObtenerAsync<Pagina>(
                http, $"api/clientes?estado=Todos&pagina={pagina}&tamanoPagina={TamanoPagina}", autorizacion, logger, ct);
            if (recibida?.Items is null)
                return Result<IReadOnlyDictionary<int, ClienteActual>>.Fail(MensajeNoDisponible, TipoError.NoDisponible);

            foreach (var cliente in recibida.Items.Where(c => pendientes.Remove(c.Id)))
                clientes[cliente.Id] = cliente;

            if (pagina >= recibida.TotalPaginas) break;
        }

        return Result<IReadOnlyDictionary<int, ClienteActual>>.Ok(clientes);
    }

    private sealed record Pagina(IReadOnlyList<ClienteActual> Items, int TotalPaginas);
}
