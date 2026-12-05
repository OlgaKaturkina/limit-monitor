namespace LimitMonitor;

internal sealed record ProbeResult<T>(T? Value, string? Error) where T : class
{
    public static ProbeResult<T> Success(T value) => new(value, null);
    public static ProbeResult<T> Failure(string error) => new(null, error);
}
