namespace MDMS.Domain.Entities;

public partial class EnterpriseSetting
{
    public int SettingId { get; set; }

    public int? DataRetentionPeriod { get; set; }

    public int? AutoLogoutTimer { get; set; }

    public int? AuditLogRetention { get; set; }

    public string? TimeZone { get; set; }

    public string? DefaultLanguage { get; set; }

    public string? Currency { get; set; }

    public bool? EmailNotifications { get; set; }

    public bool? Smsnotifications { get; set; }

    public string TariffMode { get; set; } = "Slab";

    public decimal FixedTariffRate { get; set; } = 5.00m;

    public string DateFormat { get; set; } = "dd/MM/yyyy";

    public DateTime? LastRetentionRunAtUtc { get; set; }

    public string? LastRetentionSummary { get; set; }
}
