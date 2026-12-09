using MDMS.Application.Billing;
using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Application.Retention;
using MDMS.Application.Security;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Globalization;

namespace MDMS.Infrastructure.Services;

public sealed class SettingsWriteService(
    MdmsDbContext dbContext,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter,
    IRolePermissionEvaluator? rolePermissionEvaluator = null) : ISettingsWriteService
{
    public async Task<MutationResult<ZoneSettingDto>> UpdateZoneSettingAsync(
        int zoneId,
        UpdateZoneSettingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = currentUserService.GetRequiredUser();

        if (actor.IsConsumer)
        {
            throw new ForbiddenAccessException();
        }

        if (actor.IsZoneAdmin)
        {
            AuthorizationScopeHelper.RequireAuthorizedZoneId(actor, zoneId);
        }

        var zoneExists = await dbContext.Zones
            .AsNoTracking()
            .AnyAsync(z => z.ZoneId == zoneId, cancellationToken);
        if (!zoneExists)
        {
            return MutationResult<ZoneSettingDto>.NotFound("Zone not found.");
        }

        var setting = await dbContext.ZoneSettings
            .FirstOrDefaultAsync(zs => zs.ZoneId == zoneId, cancellationToken);
        var previousSetting = setting is null
            ? new ZoneSetting()
            : new ZoneSetting
            {
                HighConsumptionThreshold = setting.HighConsumptionThreshold,
                LowConsumptionThreshold = setting.LowConsumptionThreshold,
                AbnormalReadingFrequency = setting.AbnormalReadingFrequency,
                InactiveMeterDuration = setting.InactiveMeterDuration,
                EmailNotifications = setting.EmailNotifications,
                Smsnotifications = setting.Smsnotifications
            };

        var nextHigh = request.HighConsumptionThreshold ?? setting?.HighConsumptionThreshold;
        var nextLow = request.LowConsumptionThreshold ?? setting?.LowConsumptionThreshold;

        if (nextHigh.HasValue && nextLow.HasValue && nextLow.Value >= nextHigh.Value)
        {
            return MutationResult<ZoneSettingDto>.ValidationError(
                nameof(request.LowConsumptionThreshold),
                "Low consumption threshold must be less than high consumption threshold.");
        }

        if (setting is null)
        {
            setting = new ZoneSetting
            {
                ZoneId = zoneId,
                HighConsumptionThreshold = request.HighConsumptionThreshold,
                LowConsumptionThreshold = request.LowConsumptionThreshold,
                AbnormalReadingFrequency = request.AbnormalReadingFrequency,
                InactiveMeterDuration = request.InactiveMeterDuration,
                EmailNotifications = request.EmailNotifications ?? true,
                Smsnotifications = request.SmsNotifications ?? false
            };
            dbContext.ZoneSettings.Add(setting);
        }
        else
        {
            if (request.HighConsumptionThreshold.HasValue)
                setting.HighConsumptionThreshold = request.HighConsumptionThreshold;
            if (request.LowConsumptionThreshold.HasValue)
                setting.LowConsumptionThreshold = request.LowConsumptionThreshold;
            if (request.AbnormalReadingFrequency.HasValue)
                setting.AbnormalReadingFrequency = request.AbnormalReadingFrequency;
            if (request.InactiveMeterDuration.HasValue)
                setting.InactiveMeterDuration = request.InactiveMeterDuration;
            if (request.EmailNotifications.HasValue)
                setting.EmailNotifications = request.EmailNotifications;
            if (request.SmsNotifications.HasValue)
                setting.Smsnotifications = request.SmsNotifications;
        }

        var changedSettings = new List<string>();
        AddAuditChange(changedSettings, nameof(setting.HighConsumptionThreshold), previousSetting.HighConsumptionThreshold, setting.HighConsumptionThreshold);
        AddAuditChange(changedSettings, nameof(setting.LowConsumptionThreshold), previousSetting.LowConsumptionThreshold, setting.LowConsumptionThreshold);
        AddAuditChange(changedSettings, nameof(setting.AbnormalReadingFrequency), previousSetting.AbnormalReadingFrequency, setting.AbnormalReadingFrequency);
        AddAuditChange(changedSettings, nameof(setting.InactiveMeterDuration), previousSetting.InactiveMeterDuration, setting.InactiveMeterDuration);
        AddAuditChange(changedSettings, nameof(setting.EmailNotifications), previousSetting.EmailNotifications, setting.EmailNotifications);
        AddAuditChange(changedSettings, nameof(setting.Smsnotifications), previousSetting.Smsnotifications, setting.Smsnotifications);

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "ZoneSetting.Update",
            $"ZoneSetting:{zoneId}",
            "Success",
            changedSettings.Count == 0
                ? $"No effective settings change for zone {zoneId}."
                : $"Updated settings for zone {zoneId}: {string.Join(", ", changedSettings)}."));

        await dbContext.SaveChangesAsync(cancellationToken);

        return MutationResult<ZoneSettingDto>.Ok(new ZoneSettingDto(
            setting.SettingId,
            setting.ZoneId,
            setting.HighConsumptionThreshold,
            setting.LowConsumptionThreshold,
            setting.AbnormalReadingFrequency,
            setting.InactiveMeterDuration,
            setting.EmailNotifications,
            setting.Smsnotifications));
    }

    public async Task<EnterpriseSettingDto?> GetCurrentEnterpriseSettingAsync(CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();
        if (!actor.IsEnterpriseAdmin)
        {
            throw new ForbiddenAccessException();
        }

        return await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => new EnterpriseSettingDto(
                e.SettingId,
                e.DataRetentionPeriod,
                e.AutoLogoutTimer,
                e.AuditLogRetention,
                e.TimeZone,
                e.DefaultLanguage,
                e.Currency,
                e.EmailNotifications,
                e.Smsnotifications,
                e.TariffMode,
                e.FixedTariffRate,
                e.DateFormat,
                e.LastRetentionRunAtUtc,
                e.LastRetentionSummary))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<MutationResult<EnterpriseSettingDto>> UpdateEnterpriseSettingAsync(
        int? settingId,
        UpdateEnterpriseSettingRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = currentUserService.GetRequiredUser();

        if (!actor.IsEnterpriseAdmin)
        {
            throw new ForbiddenAccessException();
        }

        if (rolePermissionEvaluator is not null)
        {
            await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.PoliciesManage, cancellationToken);
            if (request.TariffMode is not null || request.FixedTariffRate.HasValue)
            {
                await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.BillingTariffManage, cancellationToken);
            }
        }

        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        if (!RetentionPolicyHelper.TryValidateRetentionDays(
                request.DataRetentionPeriod,
                nameof(request.DataRetentionPeriod),
                out var dataRetentionError))
        {
            errors[nameof(request.DataRetentionPeriod)] = [dataRetentionError!];
        }

        if (!RetentionPolicyHelper.TryValidateRetentionDays(
                request.AuditLogRetention,
                nameof(request.AuditLogRetention),
                out var auditRetentionError))
        {
            errors[nameof(request.AuditLogRetention)] = [auditRetentionError!];
        }

        if (request.AutoLogoutTimer is < 1 or > 1440)
        {
            errors[nameof(request.AutoLogoutTimer)] = ["Auto-logout timer must be between 1 and 1440 minutes."];
        }

        string? normalizedTimeZone = null;
        if (request.TimeZone is not null)
        {
            normalizedTimeZone = request.TimeZone.Trim();
            if (string.IsNullOrWhiteSpace(normalizedTimeZone) ||
                normalizedTimeZone.Length > 100 ||
                !TimeZoneInfo.TryFindSystemTimeZoneById(normalizedTimeZone, out _))
            {
                errors[nameof(request.TimeZone)] = ["TimeZone must be a valid system or IANA time zone identifier."];
            }
        }

        string? normalizedLanguage = null;
        if (request.DefaultLanguage is not null)
        {
            normalizedLanguage = request.DefaultLanguage.Trim();
            if (string.IsNullOrWhiteSpace(normalizedLanguage) || normalizedLanguage.Length > 50)
            {
                errors[nameof(request.DefaultLanguage)] = ["DefaultLanguage must be between 1 and 50 characters."];
            }
        }

        string? normalizedCurrency = null;
        if (request.Currency is not null)
        {
            normalizedCurrency = request.Currency.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(normalizedCurrency) ||
                normalizedCurrency.Length is < 3 or > 10 ||
                !normalizedCurrency.All(char.IsAsciiLetter))
            {
                errors[nameof(request.Currency)] = ["Currency must be a valid 3-to-10-letter ISO currency code (e.g., INR, USD)."];
            }
        }

        string? normalizedTariffMode = null;
        if (request.TariffMode is not null)
        {
            var trimmedTariffMode = request.TariffMode.Trim();
            if (string.Equals(trimmedTariffMode, nameof(TariffMode.Slab), StringComparison.OrdinalIgnoreCase))
            {
                normalizedTariffMode = nameof(TariffMode.Slab);
            }
            else if (string.Equals(trimmedTariffMode, nameof(TariffMode.Fixed), StringComparison.OrdinalIgnoreCase))
            {
                normalizedTariffMode = nameof(TariffMode.Fixed);
            }
            else
            {
                errors[nameof(request.TariffMode)] = ["TariffMode must be either 'Slab' or 'Fixed'."];
            }
        }

        if (request.FixedTariffRate is <= 0m or > 1000.00m)
        {
            errors[nameof(request.FixedTariffRate)] = ["FixedTariffRate must be greater than 0 and at most 1000.00."];
        }

        string? normalizedDateFormat = null;
        if (request.DateFormat is not null)
        {
            normalizedDateFormat = request.DateFormat.Trim();
            if (!RetentionPolicyHelper.SupportedDateFormats.Contains(normalizedDateFormat, StringComparer.Ordinal))
            {
                errors[nameof(request.DateFormat)] = [$"DateFormat must be one of: {string.Join(", ", RetentionPolicyHelper.SupportedDateFormats)}."];
            }
        }

        if (errors.Count > 0)
        {
            return MutationResult<EnterpriseSettingDto>.ValidationErrors(errors);
        }

        EnterpriseSetting? setting;
        if (settingId.HasValue)
        {
            setting = await dbContext.EnterpriseSettings
                .FirstOrDefaultAsync(e => e.SettingId == settingId.Value, cancellationToken);
            if (setting is null)
            {
                return MutationResult<EnterpriseSettingDto>.NotFound("Enterprise setting not found.");
            }
        }
        else
        {
            setting = await dbContext.EnterpriseSettings
                .OrderBy(e => e.SettingId)
                .FirstOrDefaultAsync(cancellationToken);
            if (setting is null)
            {
                setting = new EnterpriseSetting
                {
                    DataRetentionPeriod = RetentionPolicyHelper.DefaultDataRetentionDays,
                    AutoLogoutTimer = 15,
                    AuditLogRetention = RetentionPolicyHelper.DefaultAuditLogRetentionDays,
                    TimeZone = BillingPeriodHelper.DefaultTimeZoneId,
                    DefaultLanguage = "English",
                    Currency = "INR",
                    EmailNotifications = true,
                    Smsnotifications = false,
                    TariffMode = nameof(TariffMode.Slab),
                    FixedTariffRate = TariffCalculator.DefaultFixedTariffRate,
                    DateFormat = "dd/MM/yyyy"
                };
                dbContext.EnterpriseSettings.Add(setting);
            }
        }

        if (request.DataRetentionPeriod.HasValue)
            setting.DataRetentionPeriod = request.DataRetentionPeriod;
        if (request.AutoLogoutTimer.HasValue)
            setting.AutoLogoutTimer = request.AutoLogoutTimer;
        if (request.AuditLogRetention.HasValue)
            setting.AuditLogRetention = request.AuditLogRetention;
        if (normalizedTimeZone is not null)
            setting.TimeZone = normalizedTimeZone;
        if (normalizedLanguage is not null)
            setting.DefaultLanguage = normalizedLanguage;
        if (normalizedCurrency is not null)
            setting.Currency = normalizedCurrency;
        if (request.EmailNotifications.HasValue)
            setting.EmailNotifications = request.EmailNotifications;
        if (request.SmsNotifications.HasValue)
            setting.Smsnotifications = request.SmsNotifications;
        if (normalizedTariffMode is not null)
            setting.TariffMode = normalizedTariffMode;
        if (request.FixedTariffRate.HasValue)
            setting.FixedTariffRate = decimal.Round(request.FixedTariffRate.Value, 2, MidpointRounding.AwayFromZero);
        if (normalizedDateFormat is not null)
            setting.DateFormat = normalizedDateFormat;

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "EnterpriseSetting.Update",
            $"EnterpriseSetting:{(setting.SettingId > 0 ? setting.SettingId : 1)}",
            "Success",
            $"Updated enterprise policy settings (TariffMode={setting.TariffMode}, Currency={setting.Currency}, TimeZone={setting.TimeZone}, DateFormat={setting.DateFormat}, DataRetentionDays={setting.DataRetentionPeriod}, AuditLogRetentionDays={setting.AuditLogRetention}, AutoLogoutMinutes={setting.AutoLogoutTimer})."));

        await dbContext.SaveChangesAsync(cancellationToken);

        return MutationResult<EnterpriseSettingDto>.Ok(new EnterpriseSettingDto(
            setting.SettingId,
            setting.DataRetentionPeriod,
            setting.AutoLogoutTimer,
            setting.AuditLogRetention,
            setting.TimeZone,
            setting.DefaultLanguage,
            setting.Currency,
            setting.EmailNotifications,
            setting.Smsnotifications,
            setting.TariffMode,
            setting.FixedTariffRate,
            setting.DateFormat,
            setting.LastRetentionRunAtUtc,
            setting.LastRetentionSummary));
    }

    private static void AddAuditChange<T>(ICollection<string> changes, string name, T? previous, T? current)
    {
        if (EqualityComparer<T?>.Default.Equals(previous, current))
        {
            return;
        }

        changes.Add($"{name}={FormatAuditValue(previous)}->{FormatAuditValue(current)}");
    }

    private static string FormatAuditValue<T>(T? value)
    {
        if (value is null)
        {
            return "(unset)";
        }

        return value is IFormattable formattable
            ? formattable.ToString(null, CultureInfo.InvariantCulture)
            : value.ToString() ?? string.Empty;
    }
}
