namespace MDMS.Application.DTOs;

public sealed record MutationError(
    int StatusCode,
    string ErrorCode,
    string Title,
    string Detail,
    IReadOnlyDictionary<string, string[]>? FieldErrors = null);

public sealed record MutationResult<T>(
    bool Succeeded,
    T? Value,
    MutationError? Error)
{
    public static MutationResult<T> Ok(T value) => new(true, value, null);

    public static MutationResult<T> Fail(
        int statusCode,
        string errorCode,
        string title,
        string detail,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null) =>
        new(false, default, new MutationError(statusCode, errorCode, title, detail, fieldErrors));

    public static MutationResult<T> ValidationError(
        string field,
        string message,
        string errorCode = "validation_error",
        string detail = "One or more validation errors occurred.") =>
        Fail(
            400,
            errorCode,
            "One or more validation errors occurred.",
            detail,
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                [field] = [message]
            });

    public static MutationResult<T> ValidationErrors(
        IReadOnlyDictionary<string, string[]> errors,
        string errorCode = "validation_error",
        string detail = "One or more validation errors occurred.") =>
        Fail(
            400,
            errorCode,
            "One or more validation errors occurred.",
            detail,
            errors);

    public static MutationResult<T> Forbidden(
        string detail = "You do not have permission to perform this action.",
        string errorCode = "forbidden") =>
        Fail(403, errorCode, "Access denied.", detail);

    public static MutationResult<T> NotFound(
        string detail = "The requested resource was not found.",
        string errorCode = "not_found") =>
        Fail(404, errorCode, "Resource not found.", detail);

    public static MutationResult<T> Conflict(
        string errorCode,
        string title,
        string detail,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null) =>
        Fail(409, errorCode, title, detail, fieldErrors);
}
