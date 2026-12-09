using MDMS.Domain.Entities;

namespace MDMS.Infrastructure.Services;

public sealed record EffectiveNotificationPreferences(
    bool EmailEnabled,
    bool SmsEnabled);

/// <summary>
/// Enforces strict notification channel preference hierarchy:
/// EnterpriseSetting &gt; ZoneSetting &gt; UserNotificationPreference.
/// A lower-level opt-in never overrides a higher-level channel prohibition.
/// </summary>
public static class NotificationPreferenceResolver
{
    public static EffectiveNotificationPreferences Resolve(
        EnterpriseSetting? enterpriseSetting,
        ZoneSetting? zoneSetting,
        UserNotificationPreference? userPreference)
    {
        var enterpriseEmail = enterpriseSetting?.EmailNotifications ?? true;
        var zoneEmail = zoneSetting?.EmailNotifications ?? true;
        var userEmail = userPreference?.EmailNotifications ?? true;
        var emailEnabled = enterpriseEmail && zoneEmail && userEmail;

        var enterpriseSms = enterpriseSetting?.Smsnotifications ?? false;
        var zoneSms = zoneSetting is null ? true : (zoneSetting.Smsnotifications ?? false);
        var userSms = userPreference?.Smsnotifications ?? false;
        var smsEnabled = enterpriseSms && zoneSms && userSms;

        return new EffectiveNotificationPreferences(emailEnabled, smsEnabled);
    }
}
