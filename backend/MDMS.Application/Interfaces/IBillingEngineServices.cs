using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

/// <summary>
/// Captures active tariff configuration and billing context from EnterpriseSettings (M06.1).
/// </summary>
public interface ITariffSnapshotProvider
{
    Task<TariffConfigSnapshot> GetActiveSnapshotAsync(CancellationToken cancellationToken = default);

    Task<(TariffConfigSnapshot Snapshot, string Currency, string TimeZoneId)> GetActiveBillingContextAsync(
        CancellationToken cancellationToken = default);

    TariffConfigSnapshot BuildSnapshot(string? tariffMode, decimal fixedTariffRate);
}

/// <summary>
/// Aggregates persisted MeterReadings into business-timezone monthly and daily billable consumption
/// without double-counting historical daily/hourly rollups (M06.1).
/// </summary>
public interface IBillingConsumptionAggregator
{
    Task<MeterMonthlyConsumptionResult> AggregateMeterMonthAsync(
        int meterId,
        DateOnly billingMonth,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<int, MeterMonthlyConsumptionResult>> AggregateMetersMonthAsync(
        IReadOnlyCollection<int> meterIds,
        DateOnly billingMonth,
        CancellationToken cancellationToken = default);
}
