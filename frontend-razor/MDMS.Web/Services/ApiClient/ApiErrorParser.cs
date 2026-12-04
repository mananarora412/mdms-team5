using System.Net;
using System.Text.Json;

namespace MDMS.Web.Services.ApiClient;

internal static class ApiErrorParser
{
    public static async Task<ApiReadResult<T>> ParseErrorAsync<T>(
        HttpResponseMessage response,
        CancellationToken cancellationToken)
    {
        var statusCode = (int)response.StatusCode;
        var fallback = GetDefaultMessage(response.StatusCode);

        try
        {
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (string.IsNullOrWhiteSpace(body))
            {
                return ApiReadResult<T>.Failure(fallback, statusCode);
            }

            using var document = JsonDocument.Parse(body);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ApiReadResult<T>.Failure(fallback, statusCode);
            }

            var errorCode = TryGetString(root, "errorCode");
            var validationErrors = ExtractValidationErrors(root);

            if (validationErrors is { Count: > 0 })
            {
                var flattened = string.Join(
                    " ",
                    validationErrors.Values.SelectMany(items => items).Distinct());
                return ApiReadResult<T>.Failure(
                    string.IsNullOrWhiteSpace(flattened) ? fallback : flattened,
                    statusCode,
                    errorCode,
                    validationErrors);
            }

            var message = TryGetString(root, "detail")
                ?? TryGetString(root, "message")
                ?? TryGetString(root, "title")
                ?? fallback;

            return ApiReadResult<T>.Failure(message, statusCode, errorCode);
        }
        catch (JsonException)
        {
            return ApiReadResult<T>.Failure(fallback, statusCode);
        }
    }

    private static string GetDefaultMessage(HttpStatusCode statusCode) => (int)statusCode switch
    {
        400 => "The submitted data is invalid. Please check your input and try again.",
        401 => "Your session is invalid or has expired. Please sign in again.",
        403 => "You do not have permission to access this resource.",
        404 => "The requested record was not found.",
        409 => "The request conflicted with the current state of the resource.",
        423 => "Your account is temporarily locked due to multiple failed sign-in attempts. Please try again later.",
        429 => "Too many requests. Please wait a moment and try again.",
        >= 500 => "A server error occurred while communicating with the MDMS backend. Please try again shortly.",
        _ => $"The backend request failed with HTTP {(int)statusCode}."
    };

    private static string? TryGetString(JsonElement root, string propertyName)
    {
        if (root.TryGetProperty(propertyName, out var prop) && prop.ValueKind == JsonValueKind.String)
        {
            var value = prop.GetString();
            if (!string.IsNullOrWhiteSpace(value))
            {
                return value;
            }
        }

        return null;
    }

    private static Dictionary<string, string[]>? ExtractValidationErrors(JsonElement root)
    {
        if (!root.TryGetProperty("errors", out var errorsElement) ||
            errorsElement.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var result = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in errorsElement.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Array)
            {
                continue;
            }

            var messages = property.Value.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.String)
                .Select(item => item.GetString())
                .Where(text => !string.IsNullOrWhiteSpace(text))
                .Select(text => text!)
                .Distinct()
                .ToArray();

            if (messages.Length > 0)
            {
                result[property.Name] = messages;
            }
        }

        return result.Count > 0 ? result : null;
    }
}
