namespace MDMS.Web.Services.ApiClient;

/// <summary>
/// Represents a backend read result without exposing transport exceptions to a Razor view.
/// </summary>
public sealed record ApiReadResult<T>(T? Value, string? ErrorMessage)
{
    public bool IsSuccess => ErrorMessage is null;

    public static ApiReadResult<T> Success(T value) => new(value, null);

    public static ApiReadResult<T> Failure(string message) => new(default, message);
}
