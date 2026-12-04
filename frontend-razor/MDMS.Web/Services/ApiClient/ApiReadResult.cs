using Microsoft.AspNetCore.Http;

namespace MDMS.Web.Services.ApiClient;

/// <summary>
/// Represents a backend API result without exposing transport exceptions to a Razor view.
/// </summary>
public sealed record ApiReadResult<T>(
    T? Value,
    string? ErrorMessage,
    int? StatusCode = null,
    string? ErrorCode = null,
    IReadOnlyDictionary<string, string[]>? ValidationErrors = null)
{
    public bool IsSuccess => ErrorMessage is null;

    public bool IsUnauthorized => StatusCode == StatusCodes.Status401Unauthorized;

    public bool IsForbidden => StatusCode == StatusCodes.Status403Forbidden;

    public bool IsNotFound => StatusCode == StatusCodes.Status404NotFound;

    public bool IsLocked => StatusCode == StatusCodes.Status423Locked;

    public bool IsRateLimited => StatusCode == StatusCodes.Status429TooManyRequests;

    public static ApiReadResult<T> Success(T value) => new(value, null);

    public static ApiReadResult<T> Failure(
        string message,
        int? statusCode = null,
        string? errorCode = null,
        IReadOnlyDictionary<string, string[]>? validationErrors = null) =>
        new(default, message, statusCode, errorCode, validationErrors);
}
