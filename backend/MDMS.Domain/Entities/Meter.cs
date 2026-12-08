namespace MDMS.Domain.Entities;

public partial class Meter
{
    public int MeterId { get; set; }

    public int OwnerUserId { get; set; }

    public int ZoneId { get; set; }

    public string MeterNumber { get; set; } = null!;

    public string? Address { get; set; }

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    public string Status { get; set; } = null!;

    public DateOnly? InstalledDate { get; set; }

    public string? TariffCategory { get; set; }

    public decimal? LastReading { get; set; }

    public int? ExpectedReportingIntervalSeconds { get; set; }

    public long? LastAlertEvaluatedReadingId { get; set; }

    public virtual ICollection<Alert> Alerts { get; set; } = new List<Alert>();

    public virtual ICollection<Bill> Bills { get; set; } = new List<Bill>();

    public virtual ICollection<MeterCommand> MeterCommands { get; set; } = new List<MeterCommand>();

    public virtual ICollection<MeterReading> MeterReadings { get; set; } = new List<MeterReading>();

    public virtual User User { get; set; } = null!;
}
