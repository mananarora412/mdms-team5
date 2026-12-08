using MDMS.Application.Billing;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Reads active tariff configuration and business billing context from EnterpriseSettings (M06.1).
/// Official slab rates are denominated in INR; currency display settings never trigger automatic conversion.
/// </summary>
public sealed class TariffSnapshotProvider(MdmsDbContext dbContext) : ITariffSnapshotProvider
{
    public async Task<TariffConfigSnapshot> GetActiveSnapshotAsync(CancellationToken cancellationToken = default)
    {
        var (snapshot, _, _) = await GetActiveBillingContextAsync(cancellationToken);
        return snapshot;
    }

    public async Task<(TariffConfigSnapshot Snapshot, string Currency, string TimeZoneId)> GetActiveBillingContextAsync(
        CancellationToken cancellationToken = default)
    {
        var settings = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => new
            {
                e.TariffMode,
                e.FixedTariffRate,
                e.Currency,
                e.TimeZone
            })
            .FirstOrDefaultAsync(cancellationToken);

        var snapshot = settings is null
            ? TariffCalculator.CreateOfficialSlabDefault()
            : BuildSnapshot(settings.TariffMode, settings.FixedTariffRate);

        var currency = string.IsNullOrWhiteSpace(settings?.Currency)
            ? "INR"
            : settings.Currency.Trim();

        var timeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(settings?.TimeZone);

        return (snapshot, currency, timeZone.Id);
    }

    public TariffConfigSnapshot BuildSnapshot(string? tariffMode, decimal fixedTariffRate)
    {
        var effectiveFixedRate = fixedTariffRate > 0m
            ? fixedTariffRate
            : TariffCalculator.DefaultFixedTariffRate;

        if (string.Equals(tariffMode?.Trim(), nameof(TariffMode.Fixed), StringComparison.OrdinalIgnoreCase))
        {
            return TariffCalculator.CreateFixedDefault(effectiveFixedRate);
        }

        return TariffCalculator.CreateOfficialSlabDefault(effectiveFixedRate);
    }
}
