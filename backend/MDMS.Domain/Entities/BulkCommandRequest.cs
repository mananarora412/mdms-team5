namespace MDMS.Domain.Entities;

public partial class BulkCommandRequest
{
    public long RequestId { get; set; }

    public Guid CorrelationId { get; set; }

    public string? IdempotencyKey { get; set; }

    public int RequestedByUserId { get; set; }

    public string RequestedByRole { get; set; } = null!;

    public int? ScopeZoneId { get; set; }

    public string CommandType { get; set; } = null!;

    public int TotalCount { get; set; }

    public string Status { get; set; } = null!;

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public virtual ICollection<MeterCommand> MeterCommands { get; set; } = new List<MeterCommand>();

    public virtual User RequestedByUser { get; set; } = null!;
}
