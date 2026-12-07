using System.Security.Claims;
using System.Text.Json;

namespace PuntoMarket.Ventas.Api.Security;

public static class KeycloakRolesMapper
{
    private const string RealmAccessClaim = "realm_access";
    private const string RolesProperty = "roles";

    public static void AgregarRoles(ClaimsIdentity identidad)
    {
        var realmAccess = identidad.FindFirst(RealmAccessClaim)?.Value;
        if (string.IsNullOrWhiteSpace(realmAccess))
        {
            return;
        }

        foreach (var rol in LeerRoles(realmAccess))
        {
            if (!identidad.HasClaim(identidad.RoleClaimType, rol))
            {
                identidad.AddClaim(new Claim(identidad.RoleClaimType, rol));
            }
        }
    }

    private static IReadOnlyList<string> LeerRoles(string realmAccessJson)
    {
        try
        {
            using var documento = JsonDocument.Parse(realmAccessJson);
            if (documento.RootElement.ValueKind != JsonValueKind.Object
                || !documento.RootElement.TryGetProperty(RolesProperty, out var roles)
                || roles.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            return roles.EnumerateArray()
                .Where(rol => rol.ValueKind == JsonValueKind.String)
                .Select(rol => rol.GetString())
                .OfType<string>()
                .Where(rol => rol is "Administrador" or "Cajero")
                .ToList();
        }
        catch (JsonException)
        {
            return [];
        }
    }
}
