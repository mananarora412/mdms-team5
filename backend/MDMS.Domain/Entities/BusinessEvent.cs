namespace MDMS.Domain.Entities;

public partial class BusinessEvent
{
    public string EventId { get; set; } = null!;

    public string EventType { get; set; } = null!;

    public int SchemaVersion { get; set; } = 1;

    public string PayloadJson { get; set; } = null!;

    public Guid CorrelationId { get; set; }

    public DateTime OccurredAtUtc { get; set; }

    public string Status { get; set; } = "Pending";

    public int AttemptCount { get; set; }

    public DateTime? NextAttemptAtUtc { get; set; }

    public DateTime? ClaimedAtUtc { get; set; }

    public DateTime? LeaseExpiresAtUtc { get; set; }

    public DateTime? ProcessedAtUtc { get; set; }

    public string? LastError { get; set; }
}
