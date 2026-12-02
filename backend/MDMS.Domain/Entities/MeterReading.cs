namespace MDMS.Domain.Entities;

public partial class MeterReading
{
    public long ReadingId { get; set; }

    public int MeterId { get; set; }

    public DateTime ReadingTime { get; set; }

    public decimal ReadingValue { get; set; }

    public decimal? Consumption { get; set; }

    public string? Source { get; set; }

    public string? Notes { get; set; }

    public virtual Meter Meter { get; set; } = null!;
}
