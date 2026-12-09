namespace MDMS.Application.Exceptions;

/// <summary>
/// Represents a domain, validation, or state-transition error during payment processing,
/// mapped to ProblemDetails or ValidationProblemDetails by ExceptionHandlingMiddleware.
/// </summary>
public sealed class PaymentOperationException : Exception
{
    public int StatusCode { get; }
    public string ErrorCode { get; }
    public string Title { get; }
    public IReadOnlyDictionary<string, string[]>? FieldErrors { get; }

    public PaymentOperationException(
        int statusCode,
        string errorCode,
        string title,
        string detail,
        IReadOnlyDictionary<string, string[]>? fieldErrors = null,
        Exception? innerException = null)
        : base(detail, innerException)
    {
        StatusCode = statusCode;
        ErrorCode = errorCode;
        Title = title;
        FieldErrors = fieldErrors;
    }

    public static PaymentOperationException Validation(string field, string message, string errorCode)
        => new(
            statusCode: 400,
            errorCode: errorCode,
            title: "One or more validation errors occurred.",
            detail: message,
            fieldErrors: new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                [field] = [message]
            });

    public static PaymentOperationException NotFound(string errorCode, string detail)
        => new(
            statusCode: 404,
            errorCode: errorCode,
            title: "Resource not found.",
            detail: detail);

    public static PaymentOperationException Conflict(string errorCode, string detail)
        => new(
            statusCode: 409,
            errorCode: errorCode,
            title: "Payment conflict.",
            detail: detail);

    public static PaymentOperationException GatewayError(int statusCode, string errorCode, string detail)
        => new(
            statusCode: statusCode,
            errorCode: errorCode,
            title: "Payment gateway error.",
            detail: detail);
}
