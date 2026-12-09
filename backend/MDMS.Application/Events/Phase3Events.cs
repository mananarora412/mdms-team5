namespace MDMS.Application.Events;

/// <summary>
/// RabbitMQ transport message for bulk meter command execution (PostgreSQL remains authoritative).
/// </summary>
public sealed record MeterCommandMessage(
    string MessageId,
    int SchemaVersion,
    Guid CorrelationId,
    long CommandId,
    long BatchRequestId,
    int MeterId,
    string CommandType,
    DateTime OccurredAtUtc)
{
    public const int CurrentSchemaVersion = 1;
}

/// <summary>
/// Versioned envelope for durable PostgreSQL-backed business events.
/// </summary>
public sealed record BusinessEventEnvelope<TPayload>(
    string EventId,
    string EventType,
    int SchemaVersion,
    DateTime OccurredAtUtc,
    Guid CorrelationId,
    TPayload Payload);

public sealed record BillGeneratedPayload(
    int BillId,
    int MeterId,
    int UserId,
    int ZoneId,
    DateOnly BillingMonth,
    decimal TotalAmount,
    string Currency,
    DateOnly DueDate);

public sealed record BillDueSoonPayload(
    int BillId,
    int MeterId,
    int UserId,
    int ZoneId,
    DateOnly BillingMonth,
    decimal TotalAmount,
    string Currency,
    DateOnly DueDate,
    int DaysUntilDue);

public sealed record BillOverduePayload(
    int BillId,
    int MeterId,
    int UserId,
    int ZoneId,
    DateOnly BillingMonth,
    decimal LateFee,
    decimal TotalAmount,
    string Currency,
    DateOnly DueDate);

public sealed record PaymentCompletedPayload(
    long PaymentTransactionId,
    int BillId,
    int MeterId,
    int UserId,
    int ZoneId,
    decimal Amount,
    string Currency,
    string Provider,
    string? ReceiptNumber,
    DateTime CompletedAtUtc);

public sealed record PaymentFailedPayload(
    long PaymentTransactionId,
    int BillId,
    int UserId,
    decimal Amount,
    string Currency,
    string Provider,
    string? FailureReason,
    DateTime OccurredAtUtc);

public sealed record AlertCreatedPayload(
    int AlertId,
    int ZoneId,
    int? MeterId,
    int? OwnerUserId,
    string RuleType,
    string Severity,
    decimal? ObservedValue,
    decimal? ThresholdValue,
    DateTime OccurredAtUtc);

public sealed record AlertLifecycleChangedPayload(
    int AlertId,
    int ZoneId,
    int? MeterId,
    int ActorUserId,
    string PreviousStatus,
    string Status,
    string? Note,
    DateTime OccurredAtUtc);

/// <summary>
/// Recoverable watermark batch for evaluating committed readings without persisting one BusinessEvent per reading.
/// </summary>
public sealed record ReadingEvaluationBatch(
    int MeterId,
    int ZoneId,
    int OwnerUserId,
    long FromExclusiveReadingId,
    long ToInclusiveReadingId,
    DateTime LatestReadingTimeUtc);

/// <summary>
/// Internal Worker-to-API invalidation payload posted over authenticated HTTP bridge.
/// </summary>
public sealed record RealtimeInvalidationEvent(
    string EventType,
    string ScopeType,
    int? ScopeId,
    long? EntityId,
    DateTime OccurredAtUtc,
    Guid CorrelationId);

/// <summary>
/// Minimal client-facing SignalR invalidation message (never exposes internal business payloads).
/// </summary>
public sealed record SignalRInvalidationMessage(
    string EventType,
    long? EntityId,
    DateTime OccurredAtUtc);
