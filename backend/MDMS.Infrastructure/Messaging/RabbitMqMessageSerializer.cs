using System.Text.Json;
using MDMS.Application.Events;

namespace MDMS.Infrastructure.Messaging;

public enum MessageValidationFailureKind
{
    None = 0,
    MalformedPayload = 1,
    MissingRequiredFields = 2,
    UnsupportedSchemaVersion = 3
}

public static class RabbitMqMessageSerializer
{
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ReadOnlyMemory<byte> Serialize(MeterCommandMessage message)
    {
        ArgumentNullException.ThrowIfNull(message);
        return JsonSerializer.SerializeToUtf8Bytes(message, JsonOptions);
    }

    public static bool TryDeserialize(
        ReadOnlyMemory<byte> body,
        out MeterCommandMessage? message,
        out MessageValidationFailureKind failureKind,
        out string? error)
    {
        if (body.IsEmpty)
        {
            message = null;
            failureKind = MessageValidationFailureKind.MalformedPayload;
            error = "Message payload is empty.";
            return false;
        }

        try
        {
            message = JsonSerializer.Deserialize<MeterCommandMessage>(body.Span, JsonOptions);
        }
        catch (JsonException ex)
        {
            message = null;
            failureKind = MessageValidationFailureKind.MalformedPayload;
            error = $"Malformed JSON payload: {ex.Message}";
            return false;
        }

        if (message is null)
        {
            failureKind = MessageValidationFailureKind.MalformedPayload;
            error = "Deserialized message was null.";
            return false;
        }

        return Validate(message, out failureKind, out error);
    }

    public static bool Validate(
        MeterCommandMessage message,
        out MessageValidationFailureKind failureKind,
        out string? error)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (message.SchemaVersion != MeterCommandMessage.CurrentSchemaVersion)
        {
            failureKind = MessageValidationFailureKind.UnsupportedSchemaVersion;
            error = $"Unsupported SchemaVersion '{message.SchemaVersion}'. Expected {MeterCommandMessage.CurrentSchemaVersion}.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(message.MessageId))
        {
            failureKind = MessageValidationFailureKind.MissingRequiredFields;
            error = "MessageId is required.";
            return false;
        }

        if (message.CorrelationId == Guid.Empty)
        {
            failureKind = MessageValidationFailureKind.MissingRequiredFields;
            error = "CorrelationId is required.";
            return false;
        }

        if (message.CommandId <= 0 || message.BatchRequestId <= 0 || message.MeterId <= 0)
        {
            failureKind = MessageValidationFailureKind.MissingRequiredFields;
            error = "CommandId, BatchRequestId, and MeterId must be positive integers.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(message.CommandType))
        {
            failureKind = MessageValidationFailureKind.MissingRequiredFields;
            error = "CommandType is required.";
            return false;
        }

        if (message.OccurredAtUtc == default)
        {
            failureKind = MessageValidationFailureKind.MissingRequiredFields;
            error = "OccurredAtUtc is required.";
            return false;
        }

        failureKind = MessageValidationFailureKind.None;
        error = null;
        return true;
    }
}
