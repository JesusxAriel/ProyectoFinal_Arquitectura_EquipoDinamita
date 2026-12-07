namespace PuntoMarket.Reportes.Domain;

/// <summary>Clase de error: permite a la capa de API elegir el código HTTP sin leer el texto del mensaje.</summary>
public enum TipoError
{
    /// <summary>Los datos recibidos no son válidos (400).</summary>
    Validacion,

    /// <summary>Otro servicio no responde (503).</summary>
    NoDisponible
}

public class Result
{
    public bool IsOk { get; }
    public bool IsFail => !IsOk;
    public string Error { get; }
    public TipoError Tipo { get; }
    protected Result(bool ok, string error, TipoError tipo) { IsOk = ok; Error = error; Tipo = tipo; }
    public static Result Ok() => new(true, "", TipoError.Validacion);
    public static Result Fail(string error, TipoError tipo = TipoError.Validacion) => new(false, error, tipo);
}

public class Result<T> : Result
{
    public T Value { get; }
    private Result(bool ok, T value, string error, TipoError tipo) : base(ok, error, tipo) { Value = value; }
    public static Result<T> Ok(T value) => new(true, value, "", TipoError.Validacion);
    public static new Result<T> Fail(string error, TipoError tipo = TipoError.Validacion) => new(false, default!, error, tipo);
}
