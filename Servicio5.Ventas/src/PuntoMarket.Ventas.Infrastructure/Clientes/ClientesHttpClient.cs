using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using PuntoMarket.Ventas.Application.Ports;
using PuntoMarket.Ventas.Domain;

namespace PuntoMarket.Ventas.Infrastructure.Clientes;

public sealed class ClientesHttpClient(HttpClient http, IHttpContextAccessor contexto) : IClientesClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<Result<ClienteInfo>> ObtenerActivoAsync(int clienteId, CancellationToken ct)
    {
        var bearer = contexto.HttpContext?.Request.Headers.Authorization.ToString();
        if (string.IsNullOrWhiteSpace(bearer))
            return Result<ClienteInfo>.Fail("No se pudo validar al cliente porque falta la autenticación.");

        using var request = new HttpRequestMessage(HttpMethod.Get, $"api/clientes/{clienteId}");
        request.Headers.TryAddWithoutValidation("Authorization", bearer);

        try
        {
            using var response = await http.SendAsync(request, ct);
            if (response.StatusCode == HttpStatusCode.NotFound)
                return Result<ClienteInfo>.Fail("El cliente no existe.", ErrorType.NoEncontrado);

            if (!response.IsSuccessStatusCode)
                return NoDisponible();

            var cliente = await response.Content.ReadFromJsonAsync<ClienteResponse>(JsonOptions, ct);
            if (cliente?.Id != clienteId
                || string.IsNullOrWhiteSpace(cliente.NitCi)
                || string.IsNullOrWhiteSpace(cliente.RazonSocial)
                || cliente.EstaActivo is null
                || cliente.EsGenerico is null)
                return NoDisponible();

            if (!cliente.EstaActivo.Value)
                return Result<ClienteInfo>.Fail("El cliente está inactivo.", ErrorType.Conflicto);

            return Result<ClienteInfo>.Ok(
                new ClienteInfo(clienteId, cliente.NitCi, cliente.RazonSocial, cliente.EsGenerico.Value));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return NoDisponible();
        }
        catch (Exception exception) when (
            exception is HttpRequestException or JsonException or NotSupportedException)
        {
            return NoDisponible();
        }
    }

    private static Result<ClienteInfo> NoDisponible() =>
        Result<ClienteInfo>.Fail("El servicio de clientes no está disponible.", ErrorType.NoDisponible);

    private sealed record ClienteResponse(
        int? Id,
        string? NitCi,
        string? RazonSocial,
        bool? EstaActivo,
        bool? EsGenerico);
}
