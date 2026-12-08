namespace PuntoMarket.Ventas.Domain;

public enum ErrorType { Ninguno, NoEncontrado, Conflicto, Validacion, NoDisponible }

public class Result
{
    public bool IsOk { get; }
    public bool IsFail => !IsOk;
    public string Error { get; }
    public ErrorType ErrorType { get; }
    protected Result(bool ok, string error) : this(ok, error, ErrorType.Validacion) { }
    protected Result(bool ok, string error, ErrorType errorType)
    {
        IsOk = ok;
        Error = error;
        ErrorType = ok ? ErrorType.Ninguno : errorType;
    }
    public static Result Ok() => new(true, "");
    public static Result Fail(string error) => new(false, error);
    public static Result Fail(string error, ErrorType errorType) => new(false, error, errorType);
}

public class Result<T> : Result
{
    public T Value { get; }
    private Result(bool ok, T value, string error) : base(ok, error) { Value = value; }
    private Result(bool ok, T value, string error, ErrorType errorType) : base(ok, error, errorType) { Value = value; }
    public static Result<T> Ok(T value) => new(true, value, "");
    public static new Result<T> Fail(string error) => new(false, default!, error);
    public static new Result<T> Fail(string error, ErrorType errorType) => new(false, default!, error, errorType);
}
