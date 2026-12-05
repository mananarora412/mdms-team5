using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class SettingsWriteService(
    MdmsDbContext dbContext,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter) : ISettingsWriteService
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

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "ZoneSetting.Update",
            $"ZoneSetting:{zoneId}",
            "Success",
            $"Updated settings for zone {zoneId}."));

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
                e.Smsnotifications))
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

        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);

        string? normalizedTimeZone = null;
        if (request.TimeZone is not null)
        {
            normalizedTimeZone = request.TimeZone.Trim();
            if (string.IsNullOrWhiteSpace(normalizedTimeZone) ||
                !TimeZoneInfo.TryFindSystemTimeZoneById(normalizedTimeZone, out _))
            {
                errors[nameof(request.TimeZone)] = ["TimeZone must be a valid system or IANA time zone identifier."];
            }
        }

        string? normalizedLanguage = null;
        if (request.DefaultLanguage is not null)
        {
            normalizedLanguage = request.DefaultLanguage.Trim();
            if (string.IsNullOrWhiteSpace(normalizedLanguage))
            {
                errors[nameof(request.DefaultLanguage)] = ["DefaultLanguage cannot be empty."];
            }
        }

        string? normalizedCurrency = null;
        if (request.Currency is not null)
        {
            normalizedCurrency = request.Currency.Trim().ToUpperInvariant();
            if (string.IsNullOrWhiteSpace(normalizedCurrency) || normalizedCurrency.Length < 3)
            {
                errors[nameof(request.Currency)] = ["Currency must be a valid currency code (e.g., INR, USD)."];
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
                    Currency = "INR",
                    EmailNotifications = true,
                    Smsnotifications = false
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

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "EnterpriseSetting.Update",
            $"EnterpriseSetting:{(setting.SettingId > 0 ? setting.SettingId : 1)}",
            "Success",
            "Updated enterprise settings."));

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
            setting.Smsnotifications));
    }
}
