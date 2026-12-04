namespace MDMS.Application.Exceptions;

/// <summary>
/// Thrown when an authenticated user attempts to access a resource or scope outside their permissions.
/// Mapped to HTTP 403 Forbidden ProblemDetails by ExceptionHandlingMiddleware.
/// </summary>
public sealed class ForbiddenAccessException(
    string message = "You do not have permission to access this resource.",
    string errorCode = "forbidden") : Exception(message)
{
    public string ErrorCode { get; } = errorCode;
}
