namespace PuntoMarket.Clientes.Application.Dtos;

public sealed class GuardarClienteRequest
{
    public string? NitCi { get; set; }
    public string? RazonSocial { get; set; }
    public string? Correo { get; set; }
    public string? Telefono { get; set; }
}
