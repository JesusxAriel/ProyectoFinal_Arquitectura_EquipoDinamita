namespace PuntoMarket.Frontend.Catalogos;

public sealed record ResultadoOperacion<T>(bool Ok, int Status, T? Data, string? Mensaje,
    IReadOnlyDictionary<string, string[]>? ErroresCampos = null, string? Codigo = null);
