namespace MDMS.Application.Exceptions;

public sealed class ConcurrencyConflictException(
    string message = "The record was modified by another request. Reload the latest data and try again.",
    Exception? innerException = null)
    : Exception(message, innerException)
{
    public string ErrorCode { get; } = "concurrency_conflict";
}
