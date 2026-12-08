namespace PuntoMarket.Frontend.Catalogos;

public sealed record ProveedorVm(
    string Id, string NombreEmpresa, string NumeroEmpresa, string? CorreoReferencia, bool EsAutogestionado,
    bool EstaActivo, string IdUsuarioAdmin, string? IdUsuarioActualizacion, DateTime FechaCreacion, DateTime? FechaActualizacion);

public sealed record PaginaVm(IReadOnlyList<ProveedorVm> Items, int Pagina, int TamanoPagina, long Total, int TotalPaginas);

public sealed class ProveedorFormVm
{
    public string? NombreEmpresa { get; set; }
    public string? NumeroEmpresa { get; set; }
    public string? CorreoReferencia { get; set; }
    public bool EsAutogestionado { get; set; }
}

public sealed record ConsultaVm(string? Busqueda, string Estado, string OrdenarPor, bool Descendente, int Pagina, int TamanoPagina);
