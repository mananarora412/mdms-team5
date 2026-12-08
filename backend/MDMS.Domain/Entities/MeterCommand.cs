namespace MDMS.Domain.Entities;

public partial class MeterCommand
{
    public long CommandId { get; set; }

    public long RequestId { get; set; }

    public int MeterId { get; set; }

    public string CommandType { get; set; } = null!;

    public string Status { get; set; } = null!;

    public int AttemptCount { get; set; }

    public string? MessageId { get; set; }

    public string? ResultSummary { get; set; }

    public string? ResultPayloadJson { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime? QueuedAtUtc { get; set; }

    public DateTime? ClaimedAtUtc { get; set; }

    public DateTime? LeaseExpiresAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public virtual Meter Meter { get; set; } = null!;

    public virtual BulkCommandRequest Request { get; set; } = null!;
}
