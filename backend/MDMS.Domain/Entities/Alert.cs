namespace MDMS.Domain.Entities;

public partial class Alert
{
    public int AlertId { get; set; }

    public int ZoneId { get; set; }

    public int? MeterId { get; set; }

    public string Title { get; set; } = null!;

    public string? Description { get; set; }

    public string Severity { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string RuleType { get; set; } = "Manual";

    public decimal? ObservedValue { get; set; }

    public decimal? ThresholdValue { get; set; }

    public DateTime? EvaluationWindowStartUtc { get; set; }

    public DateTime? EvaluationWindowEndUtc { get; set; }

    public int? AcknowledgedByUserId { get; set; }

    public DateTime? AcknowledgedAtUtc { get; set; }

    public int? ResolvedByUserId { get; set; }

    public DateTime? ResolvedAtUtc { get; set; }

    public string? ResolutionNote { get; set; }

    public DateTime? CreatedAt { get; set; }

    public virtual User? AcknowledgedByUser { get; set; }

    public virtual Meter? Meter { get; set; }

    public virtual User? ResolvedByUser { get; set; }

    public virtual Zone Zone { get; set; } = null!;
}
