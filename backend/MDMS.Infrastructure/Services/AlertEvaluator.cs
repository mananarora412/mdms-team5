using MDMS.Application.Billing;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Evaluates committed readings and scheduled zone thresholds. Each meter is serialized with a
/// PostgreSQL row lock so watermarks and unresolved-alert deduplication remain safe across workers.
/// </summary>
public sealed class AlertEvaluator(
    MdmsDbContext dbContext,
    IBusinessEventPublisher eventPublisher,
    IAuditWriter auditWriter,
    TimeProvider timeProvider,
    ILogger<AlertEvaluator> logger) : IAlertEvaluator
{
    private const int MinimumDailyCoveragePercent = 80;
    private static readonly TimeSpan MinimumDaySpan = TimeSpan.FromHours(21.6);

    public async Task<int> EvaluateBatchAsync(
        ReadingEvaluationBatch batch,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (batch.MeterId <= 0 || batch.ToInclusiveReadingId <= 0)
        {
            return 0;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var meter = await LockMeterAsync(batch.MeterId, cancellationToken);
        if (meter is null || !string.Equals(meter.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var readings = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => r.MeterId == meter.MeterId
                && r.ReadingId > (meter.LastAlertEvaluatedReadingId ?? 0L)
                && r.ReadingId <= batch.ToInclusiveReadingId)
            .OrderBy(r => r.ReadingId)
            .ToListAsync(cancellationToken);

        if (readings.Count == 0)
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var zoneSetting = await dbContext.ZoneSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.ZoneId == meter.ZoneId, cancellationToken);
        var timeZone = await GetBusinessTimeZoneAsync(cancellationToken);
        var seenWindows = new HashSet<(string RuleType, DateTime WindowStartUtc)>();
        var createdCount = 0;

        foreach (var reading in readings)
        {
            createdCount += await EvaluateReadingAsync(
                meter,
                reading,
                zoneSetting,
                timeZone,
                seenWindows,
                cancellationToken);
        }

        meter.LastAlertEvaluatedReadingId = readings[^1].ReadingId;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return createdCount;
    }

    /// <summary>
    /// Runs the scheduled rules: yesterday's completed-day low-consumption check and the
    /// inactive-meter check. It is safe to call repeatedly; each incident has a stable window key.
    /// </summary>
    public async Task<int> EvaluateInactiveMetersAsync(CancellationToken cancellationToken = default)
    {
        var meterIds = await dbContext.Meters
            .AsNoTracking()
            .Where(m => m.Status == "Active")
            .OrderBy(m => m.MeterId)
            .Select(m => m.MeterId)
            .ToListAsync(cancellationToken);

        var createdCount = 0;
        foreach (var meterId in meterIds)
        {
            cancellationToken.ThrowIfCancellationRequested();
            createdCount += await EvaluateScheduledRulesForMeterAsync(meterId, cancellationToken);
        }

        if (createdCount > 0)
        {
            logger.LogInformation("Scheduled alert scan created {AlertCount} alerts.", createdCount);
        }

        return createdCount;
    }

    private async Task<int> EvaluateReadingAsync(
        Meter meter,
        MeterReading reading,
        ZoneSetting? setting,
        TimeZoneInfo timeZone,
        HashSet<(string RuleType, DateTime WindowStartUtc)> seenWindows,
        CancellationToken cancellationToken)
    {
        if (setting is null)
        {
            return 0;
        }

        var readingTimeUtc = AsUtc(reading.ReadingTime);
        var localDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(readingTimeUtc, timeZone));
        var (dayStartUtc, dayEndUtc) = GetBusinessDayWindow(localDate, timeZone);
        var createdCount = 0;

        if (setting.HighConsumptionThreshold is { } highThreshold)
        {
            var dayConsumption = await dbContext.MeterReadings
                .AsNoTracking()
                .Where(r => r.MeterId == meter.MeterId
                    && r.ReadingTime >= dayStartUtc
                    && r.ReadingTime <= readingTimeUtc)
                .SumAsync(r => (decimal?)r.Consumption, cancellationToken) ?? 0m;

            // Equality is deliberately not a breach.
            if (dayConsumption > highThreshold)
            {
                createdCount += await TryCreateAlertAsync(
                    meter,
                    nameof(AlertRuleType.HighConsumption),
                    "Critical",
                    $"High consumption on {localDate:yyyy-MM-dd}",
                    $"Daily consumption exceeded the zone threshold ({highThreshold:0.######} kWh).",
                    dayConsumption,
                    highThreshold,
                    dayStartUtc,
                    readingTimeUtc,
                    seenWindows,
                    cancellationToken);
            }
        }

        if (setting.AbnormalReadingFrequency is > 0 && meter.ExpectedReportingIntervalSeconds is > 0)
        {
            var currentWindowStart = readingTimeUtc.AddHours(-1);
            var currentCount = await dbContext.MeterReadings
                .AsNoTracking()
                .CountAsync(r => r.MeterId == meter.MeterId
                    && r.ReadingTime > currentWindowStart
                    && r.ReadingTime <= readingTimeUtc,
                    cancellationToken);

            var cadence = TimeSpan.FromSeconds(meter.ExpectedReportingIntervalSeconds.Value);
            var expectedCount = 3600m / meter.ExpectedReportingIntervalSeconds.Value;
            var frequencyThreshold = expectedCount * setting.AbnormalReadingFrequency.Value;

            // Compare with the previous cadence-aligned hour so a sustained abnormal period only
            // creates one incident, even when the scan runs for every incoming reading.
            var previousWindowEnd = readingTimeUtc.Subtract(cadence);
            var previousWindowStart = previousWindowEnd.AddHours(-1);
            var previousCount = await dbContext.MeterReadings
                .AsNoTracking()
                .CountAsync(r => r.MeterId == meter.MeterId
                    && r.ReadingTime > previousWindowStart
                    && r.ReadingTime <= previousWindowEnd,
                    cancellationToken);

            if (currentCount > frequencyThreshold && previousCount <= frequencyThreshold)
            {
                createdCount += await TryCreateAlertAsync(
                    meter,
                    nameof(AlertRuleType.AbnormalFrequency),
                    "Warning",
                    "Abnormal meter reading frequency",
                    "The number of readings in a rolling hour exceeded the configured multiplier of the meter's expected cadence.",
                    currentCount,
                    frequencyThreshold,
                    currentWindowStart,
                    readingTimeUtc,
                    seenWindows,
                    cancellationToken);
            }
        }

        return createdCount;
    }

    private async Task<int> EvaluateScheduledRulesForMeterAsync(
        int meterId,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var meter = await LockMeterAsync(meterId, cancellationToken);
        if (meter is null || !string.Equals(meter.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var setting = await dbContext.ZoneSettings
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.ZoneId == meter.ZoneId, cancellationToken);
        if (setting is null)
        {
            await transaction.CommitAsync(cancellationToken);
            return 0;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var timeZone = await GetBusinessTimeZoneAsync(cancellationToken);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timeZone));
        var yesterday = today.AddDays(-1);
        var createdCount = 0;

        if (setting.LowConsumptionThreshold is { } lowThreshold)
        {
            createdCount += await EvaluateCompletedDayLowAsync(
                meter,
                setting,
                yesterday,
                lowThreshold,
                timeZone,
                nowUtc,
                cancellationToken);
        }

        if (setting.InactiveMeterDuration is > 0)
        {
            createdCount += await EvaluateInactiveMeterAsync(
                meter,
                setting.InactiveMeterDuration.Value,
                timeZone,
                nowUtc,
                cancellationToken);
        }

        if (createdCount > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return createdCount;
    }

    private async Task<int> EvaluateCompletedDayLowAsync(
        Meter meter,
        ZoneSetting setting,
        DateOnly businessDate,
        decimal threshold,
        TimeZoneInfo timeZone,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var (startUtc, endUtc) = GetBusinessDayWindow(businessDate, timeZone);
        var cadenceSeconds = meter.ExpectedReportingIntervalSeconds;
        if (cadenceSeconds is null or <= 0)
        {
            return 0;
        }

        var readings = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => r.MeterId == meter.MeterId
                && r.ReadingTime >= startUtc
                && r.ReadingTime < endUtc)
            .OrderBy(r => r.ReadingTime)
            .Select(r => new { r.ReadingTime, r.Consumption })
            .ToListAsync(cancellationToken);

        var expectedCount = (int)Math.Ceiling(TimeSpan.FromDays(1).TotalSeconds / cadenceSeconds.Value);
        var minimumCount = (int)Math.Ceiling(expectedCount * (MinimumDailyCoveragePercent / 100m));
        if (readings.Count < minimumCount || readings.Count < 2)
        {
            return 0;
        }

        var firstUtc = AsUtc(readings[0].ReadingTime);
        var lastUtc = AsUtc(readings[^1].ReadingTime);
        if (lastUtc - firstUtc < MinimumDaySpan)
        {
            return 0;
        }

        // A daily low alert requires evidence near both boundaries and sufficient readings;
        // sparse or missing data must never be reported as low consumption.
        var boundaryAllowance = TimeSpan.FromSeconds(Math.Max(600, cadenceSeconds.Value * 2L));
        if (firstUtc > startUtc + boundaryAllowance || lastUtc < endUtc - boundaryAllowance)
        {
            return 0;
        }

        var lastValidReadingUtc = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => r.MeterId == meter.MeterId)
            .OrderByDescending(r => r.ReadingTime)
            .Select(r => (DateTime?)r.ReadingTime)
            .FirstOrDefaultAsync(cancellationToken);
        var currentBusinessDate = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(nowUtc, timeZone));
        var currentBusinessStart = GetBusinessDayWindow(currentBusinessDate, timeZone).Start;
        var freshnessLimit = TimeSpan.FromSeconds(Math.Max(300, cadenceSeconds.Value * 3L));
        if (!lastValidReadingUtc.HasValue
            || AsUtc(lastValidReadingUtc.Value) < currentBusinessStart
            || nowUtc - AsUtc(lastValidReadingUtc.Value) > freshnessLimit)
        {
            return 0;
        }

        var dailyConsumption = readings.Sum(r => r.Consumption ?? 0m);
        if (dailyConsumption >= threshold)
        {
            return 0;
        }

        return await TryCreateAlertAsync(
            meter,
            nameof(AlertRuleType.LowConsumption),
            "Warning",
            $"Low consumption on {businessDate:yyyy-MM-dd}",
            $"Completed-day consumption fell below the zone threshold ({threshold:0.######} kWh).",
            dailyConsumption,
            threshold,
            startUtc,
            endUtc,
            new HashSet<(string RuleType, DateTime WindowStartUtc)>(),
            cancellationToken);
    }

    private async Task<int> EvaluateInactiveMeterAsync(
        Meter meter,
        int thresholdDays,
        TimeZoneInfo timeZone,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var lastReadingUtc = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => r.MeterId == meter.MeterId)
            .OrderByDescending(r => r.ReadingTime)
            .Select(r => (DateTime?)r.ReadingTime)
            .FirstOrDefaultAsync(cancellationToken);

        DateTime inactiveSinceUtc;
        if (lastReadingUtc.HasValue)
        {
            inactiveSinceUtc = AsUtc(lastReadingUtc.Value);
        }
        else if (meter.InstalledDate.HasValue)
        {
            var installedLocal = DateTime.SpecifyKind(
                meter.InstalledDate.Value.ToDateTime(TimeOnly.MinValue),
                DateTimeKind.Unspecified);
            inactiveSinceUtc = TimeZoneInfo.ConvertTimeToUtc(installedLocal, timeZone);
        }
        else
        {
            // Without a reading or installation date there is no evidence to call the meter inactive.
            return 0;
        }

        var inactiveFor = nowUtc - inactiveSinceUtc;
        var threshold = TimeSpan.FromDays(thresholdDays);
        if (inactiveFor <= threshold)
        {
            return 0;
        }

        var incidentWindowStart = inactiveSinceUtc.Add(threshold);
        return await TryCreateAlertAsync(
            meter,
            nameof(AlertRuleType.InactiveMeter),
            "Warning",
            "Meter has stopped reporting",
            $"No valid meter reading has been received for more than {thresholdDays} days.",
            (decimal)inactiveFor.TotalDays,
            thresholdDays,
            incidentWindowStart,
            nowUtc,
            new HashSet<(string RuleType, DateTime WindowStartUtc)>(),
            cancellationToken);
    }

    private async Task<int> TryCreateAlertAsync(
        Meter meter,
        string ruleType,
        string severity,
        string title,
        string description,
        decimal observedValue,
        decimal thresholdValue,
        DateTime windowStartUtc,
        DateTime windowEndUtc,
        HashSet<(string RuleType, DateTime WindowStartUtc)> seenWindows,
        CancellationToken cancellationToken)
    {
        windowStartUtc = AsUtc(windowStartUtc);
        windowEndUtc = AsUtc(windowEndUtc);
        if (!seenWindows.Add((ruleType, windowStartUtc)))
        {
            return 0;
        }

        var alreadyEvaluated = await dbContext.Alerts
            .AsNoTracking()
            .AnyAsync(a => a.MeterId == meter.MeterId
                && a.RuleType == ruleType
                && a.EvaluationWindowStartUtc == windowStartUtc,
                cancellationToken);
        if (alreadyEvaluated)
        {
            return 0;
        }

        var unresolvedExists = await dbContext.Alerts
            .AsNoTracking()
            .AnyAsync(a => a.MeterId == meter.MeterId
                && a.RuleType == ruleType
                && (a.Status == "Open" || a.Status == "Acknowledged"),
                cancellationToken);
        if (unresolvedExists)
        {
            return 0;
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var alert = new Alert
        {
            ZoneId = meter.ZoneId,
            MeterId = meter.MeterId,
            Title = title,
            Description = description,
            Severity = severity,
            Status = "Open",
            RuleType = ruleType,
            ObservedValue = observedValue,
            ThresholdValue = thresholdValue,
            EvaluationWindowStartUtc = windowStartUtc,
            EvaluationWindowEndUtc = windowEndUtc,
            CreatedAt = nowUtc
        };
        dbContext.Alerts.Add(alert);
        auditWriter.Add(new AuditEntry(
            null,
            "Alert.AutoCreated",
            $"Meter:{meter.MeterId}",
            "Success",
            $"Rule={ruleType}; observed={observedValue:0.######}; threshold={thresholdValue:0.######}."));

        // The alert and durable event are saved in the caller's meter transaction together.
        // Save once here to obtain AlertId for a stable event id; the enclosing transaction keeps
        // both writes atomic.
        await dbContext.SaveChangesAsync(cancellationToken);
        var correlationId = Guid.NewGuid();
        eventPublisher.Stage(new BusinessEventEnvelope<AlertCreatedPayload>(
            EventId: $"alert-created:{alert.AlertId}",
            EventType: "AlertCreated",
            SchemaVersion: 1,
            OccurredAtUtc: nowUtc,
            CorrelationId: correlationId,
            Payload: new AlertCreatedPayload(
                alert.AlertId,
                alert.ZoneId,
                alert.MeterId,
                meter.OwnerUserId,
                alert.RuleType,
                alert.Severity,
                alert.ObservedValue,
                alert.ThresholdValue,
                nowUtc)));

        return 1;
    }

    private async Task<Meter?> LockMeterAsync(int meterId, CancellationToken cancellationToken)
        => await dbContext.Meters
            .FromSqlInterpolated($"SELECT * FROM \"Meters\" WHERE \"MeterId\" = {meterId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

    private async Task<TimeZoneInfo> GetBusinessTimeZoneAsync(CancellationToken cancellationToken)
    {
        var timeZoneId = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(s => s.SettingId)
            .Select(s => s.TimeZone)
            .FirstOrDefaultAsync(cancellationToken);
        return BillingPeriodHelper.ResolveTimeZoneOrDefault(timeZoneId);
    }

    private static (DateTime Start, DateTime End) GetBusinessDayWindow(DateOnly date, TimeZoneInfo timeZone)
    {
        var startLocal = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        var endLocal = DateTime.SpecifyKind(date.AddDays(1).ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        return (
            TimeZoneInfo.ConvertTimeToUtc(startLocal, timeZone),
            TimeZoneInfo.ConvertTimeToUtc(endLocal, timeZone));
    }

    private static DateTime AsUtc(DateTime value)
        => value.Kind == DateTimeKind.Utc ? value : DateTime.SpecifyKind(value, DateTimeKind.Utc);
}
