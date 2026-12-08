namespace PuntoMarket.Productos.Adapters.In.Api.Security;

public sealed class AuthSettings
{
    public const string SectionName = "Authentication:Jwt";

    public string Authority { get; set; } = string.Empty;
    public string? MetadataAddress { get; set; }
    public string Audience { get; set; } = string.Empty;
    public bool RequireHttpsMetadata { get; set; } = true;

    public string UserIdClaim { get; set; } = "preferred_username";

    public string[] RoleClaimPaths { get; set; } = ["realm_access.roles", "roles"];

    public Dictionary<string, string[]> RoleMapping { get; set; } = new()
    {
        [Roles.Administrador] = [Roles.Administrador],
        [Roles.Cajero] = [Roles.Cajero]
    };
}
