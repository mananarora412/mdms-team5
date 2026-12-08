using MDMS.Domain.Entities;

namespace MDMS.Infrastructure.Persistence;

/// <summary>
/// Canonical default threshold and notification settings for newly created or backfilled zones.
/// </summary>
public static class ZoneSettingDefaults
{
    public const decimal HighConsumptionThreshold = 25.00m;
    public const decimal LowConsumptionThreshold = 2.00m;
    public const int AbnormalReadingFrequency = 3;
    public const int InactiveMeterDuration = 30;
    public const bool EmailNotifications = true;
    public const bool SmsNotifications = false;

    public static ZoneSetting CreateDefault(int zoneId) => new()
    {
        ZoneId = zoneId,
        HighConsumptionThreshold = HighConsumptionThreshold,
        LowConsumptionThreshold = LowConsumptionThreshold,
        AbnormalReadingFrequency = AbnormalReadingFrequency,
        InactiveMeterDuration = InactiveMeterDuration,
        EmailNotifications = EmailNotifications,
        Smsnotifications = SmsNotifications
    };
}
