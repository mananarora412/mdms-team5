using MDMS.Application.Billing;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Aggregates persisted MeterReadings into business-timezone monthly and daily consumption
/// using half-open UTC boundaries and M05 rollup deduplication (M06.1).
///
/// Interval attribution convention:
/// Each reading's interval consumption is attributed to the business-timezone calendar date
/// (and billing month) of its UTC ReadingTime timestamp. Intervals spanning midnight or month
/// boundaries are not prorated across days.
/// </summary>
public sealed class BillingConsumptionAggregator(MdmsDbContext dbContext) : IBillingConsumptionAggregator
{
    public async Task<MeterMonthlyConsumptionResult> AggregateMeterMonthAsync(
        int meterId,
        DateOnly billingMonth,
        CancellationToken cancellationToken = default)
    {
        if (meterId <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(meterId), meterId, "MeterId must be positive.");
        }

        var results = await AggregateMetersMonthAsync([meterId], billingMonth, cancellationToken);
        if (!results.TryGetValue(meterId, out var result))
        {
            throw new KeyNotFoundException($"Meter {meterId} was not found.");
        }

        return result;
    }

    public async Task<IReadOnlyDictionary<int, MeterMonthlyConsumptionResult>> AggregateMetersMonthAsync(
        IReadOnlyCollection<int> meterIds,
        DateOnly billingMonth,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(meterIds);

        var distinctMeterIds = meterIds.Where(id => id > 0).Distinct().ToList();
        if (distinctMeterIds.Count == 0)
        {
            return new Dictionary<int, MeterMonthlyConsumptionResult>();
        }

        var configuredTimeZone = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => e.TimeZone)
            .FirstOrDefaultAsync(cancellationToken);

        var businessTimeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(configuredTimeZone);
        var period = BillingPeriodHelper.GetPeriod(billingMonth, businessTimeZone);

        var meters = await dbContext.Meters
            .AsNoTracking()
            .Where(m => distinctMeterIds.Contains(m.MeterId))
            .Select(m => new
            {
                m.MeterId,
                m.MeterNumber,
                m.Status,
                m.InstalledDate
            })
            .ToListAsync(cancellationToken);

        if (meters.Count == 0)
        {
            return new Dictionary<int, MeterMonthlyConsumptionResult>();
        }

        var foundMeterIds = meters.Select(m => m.MeterId).ToList();

        var periodReadings = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => foundMeterIds.Contains(r.MeterId)
                && r.ReadingTime >= period.PeriodStartUtc
                && r.ReadingTime < period.PeriodEndExclusiveUtc)
            .OrderBy(r => r.MeterId)
            .ThenBy(r => r.ReadingTime)
            .ThenBy(r => r.ReadingId)
            .Select(r => new RawReadingRow(
                r.MeterId,
                r.ReadingTime,
                r.ReadingValue,
                r.Consumption,
                r.Notes))
            .ToListAsync(cancellationToken);

        // Fetch the most recent reading prior to the period start per meter for opening register continuity.
        var priorReadings = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => foundMeterIds.Contains(r.MeterId) && r.ReadingTime < period.PeriodStartUtc)
            .GroupBy(r => r.MeterId)
            .Select(g => new
            {
                MeterId = g.Key,
                OpeningReadingValue = g
                    .OrderByDescending(r => r.ReadingTime)
                    .ThenByDescending(r => r.ReadingId)
                    .Select(r => (decimal?)r.ReadingValue)
                    .FirstOrDefault()
            })
            .ToDictionaryAsync(x => x.MeterId, x => x.OpeningReadingValue, cancellationToken);

        var readingsByMeter = periodReadings
            .GroupBy(r => r.MeterId)
            .ToDictionary(g => g.Key, g => g.ToList());

        var totalDaysInPeriod = period.PeriodEndDate.DayNumber - period.PeriodStartDate.DayNumber + 1;
        var results = new Dictionary<int, MeterMonthlyConsumptionResult>(meters.Count);

        foreach (var meter in meters)
        {
            priorReadings.TryGetValue(meter.MeterId, out var openingReadingValue);
            readingsByMeter.TryGetValue(meter.MeterId, out var rawList);

            var usableRows = (rawList ?? [])
                .Where(r => r.Consumption.HasValue)
                .ToList();

            var dedupedKeys = new HashSet<(DateTime ReadingTime, string? Notes)>();
            if (usableRows.Count > 0)
            {
                var dedupedSamples = ReportingTimeHelper.DeduplicateHourlyAndDailyRollups(
                    usableRows.Select(r => new ReportingTimeHelper.ConsumptionSample(
                        r.MeterId,
                        r.ReadingTime,
                        r.Consumption!.Value,
                        r.Notes)));

                foreach (var s in dedupedSamples)
                {
                    dedupedKeys.Add((s.ReadingTime, s.Notes));
                }
            }

            // Preserve chronological order and ReadingValue from deduped rows.
            var dedupedRows = usableRows
                .Where(r => dedupedKeys.Contains((r.ReadingTime, r.Notes)))
                .ToList();

            var byBusinessDate = dedupedRows
                .GroupBy(r => BillingPeriodHelper.ToBusinessDate(r.ReadingTime, businessTimeZone))
                .ToDictionary(
                    g => g.Key,
                    g => (
                        Consumption: g.Sum(r => r.Consumption!.Value),
                        ClosingReading: g.OrderBy(r => r.ReadingTime).Last().ReadingValue,
                        Count: g.Count()));

            var dailyBreakdown = new List<DailyConsumptionSummary>(totalDaysInPeriod);
            var runningClosingReading = openingReadingValue ?? 0m;
            var totalConsumption = 0m;
            var daysWithReadings = 0;

            for (var dayIndex = 0; dayIndex < totalDaysInPeriod; dayIndex++)
            {
                var date = period.PeriodStartDate.AddDays(dayIndex);
                if (byBusinessDate.TryGetValue(date, out var dayData))
                {
                    runningClosingReading = dayData.ClosingReading;
                    totalConsumption += dayData.Consumption;
                    daysWithReadings++;

                    dailyBreakdown.Add(new DailyConsumptionSummary(
                        ReadingDate: date,
                        Consumption: dayData.Consumption,
                        ClosingMeterReading: dayData.ClosingReading,
                        HasReadings: true,
                        ReadingCount: dayData.Count));
                }
                else
                {
                    dailyBreakdown.Add(new DailyConsumptionSummary(
                        ReadingDate: date,
                        Consumption: 0m,
                        ClosingMeterReading: runningClosingReading,
                        HasReadings: false,
                        ReadingCount: 0));
                }
            }

            var hasUsableReadings = dedupedRows.Count > 0;
            var firstReadingUtc = hasUsableReadings ? dedupedRows[0].ReadingTime : (DateTime?)null;
            var lastReadingUtc = hasUsableReadings ? dedupedRows[^1].ReadingTime : (DateTime?)null;
            var closingReadingValue = hasUsableReadings
                ? dedupedRows[^1].ReadingValue
                : openingReadingValue;

            var coverageStatus = DetermineCoverageStatus(
                hasUsableReadings: hasUsableReadings,
                totalConsumption: totalConsumption,
                daysWithReadings: daysWithReadings,
                totalDaysInPeriod: totalDaysInPeriod,
                hasPriorReadings: openingReadingValue.HasValue,
                installedDate: meter.InstalledDate,
                periodStartDate: period.PeriodStartDate);

            results[meter.MeterId] = new MeterMonthlyConsumptionResult(
                MeterId: meter.MeterId,
                MeterNumber: meter.MeterNumber,
                MeterStatus: meter.Status,
                InstalledDate: meter.InstalledDate,
                Period: period,
                TotalConsumption: totalConsumption,
                DaysWithReadings: daysWithReadings,
                TotalDaysInPeriod: totalDaysInPeriod,
                TotalReadingsCount: dedupedRows.Count,
                FirstReadingUtc: firstReadingUtc,
                LastReadingUtc: lastReadingUtc,
                OpeningReadingValue: openingReadingValue,
                ClosingReadingValue: closingReadingValue,
                CoverageStatus: coverageStatus,
                HasUsableReadings: hasUsableReadings,
                DailyBreakdown: dailyBreakdown);
        }

        return results;
    }

    private static ConsumptionCoverageStatus DetermineCoverageStatus(
        bool hasUsableReadings,
        decimal totalConsumption,
        int daysWithReadings,
        int totalDaysInPeriod,
        bool hasPriorReadings,
        DateOnly? installedDate,
        DateOnly periodStartDate)
    {
        if (!hasUsableReadings)
        {
            var isNewlyCommissioned = !hasPriorReadings
                || (installedDate.HasValue && installedDate.Value > periodStartDate);
            return isNewlyCommissioned
                ? ConsumptionCoverageStatus.NewlyCommissionedNoReadings
                : ConsumptionCoverageStatus.NoUsableReadings;
        }

        if (totalConsumption == 0m)
        {
            return ConsumptionCoverageStatus.ValidZeroConsumption;
        }

        return daysWithReadings < totalDaysInPeriod
            ? ConsumptionCoverageStatus.Partial
            : ConsumptionCoverageStatus.Complete;
    }

    private sealed record RawReadingRow(
        int MeterId,
        DateTime ReadingTime,
        decimal ReadingValue,
        decimal? Consumption,
        string? Notes);
}
