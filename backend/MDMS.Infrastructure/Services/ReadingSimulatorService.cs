using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Thread-safe singleton cursor maintaining fair round-robin meter participation across simulator cycles.
/// </summary>
public sealed class SimulatorRoundRobinCursor
{
    private int _lastMeterId;

    public int GetCursor() => Volatile.Read(ref _lastMeterId);

    public void SetCursor(int meterId) => Volatile.Write(ref _lastMeterId, meterId);
}

public sealed class DefaultSimulatorRandomSource : ISimulatorRandomSource
{
    public double NextDouble() => Random.Shared.NextDouble();
}

/// <summary>
/// Generates realistic, bounded, category- and timezone-aware cumulative smart meter readings
/// and submits them through IMeterReadingIngestor.
/// </summary>
public sealed class ReadingSimulatorService(
    MdmsDbContext dbContext,
    IServiceScopeFactory scopeFactory,
    IOptions<SimulatorOptions> simulatorOptions,
    SimulatorRoundRobinCursor cursor,
    ISimulatorRandomSource randomSource,
    TimeProvider timeProvider,
    ILogger<ReadingSimulatorService> logger) : IReadingSimulatorService
{
    private readonly SimulatorOptions _options = simulatorOptions.Value;

    public async Task<SimulatorCycleResult> RunCycleAsync(CancellationToken cancellationToken = default)
    {
        var activeCount = await dbContext.Meters
            .AsNoTracking()
            .CountAsync(m => m.Status == "Active", cancellationToken);

        if (activeCount == 0)
        {
            return new SimulatorCycleResult(0, 0, 0, 0, 0, 0, _options.IntervalSeconds);
        }

        var batchLimit = Math.Max(1, _options.EffectiveMaxMetersPerCycle);
        var cyclesPerRound = Math.Max(1, (int)Math.Ceiling(activeCount / (double)batchLimit));
        var effectiveExpectedIntervalSeconds = _options.ExpectedReportingIntervalSecondsOverride
            ?? (cyclesPerRound * _options.IntervalSeconds);

        var selectedMeters = await SelectActiveMetersAsync(batchLimit, cancellationToken);
        if (selectedMeters.Count == 0)
        {
            return new SimulatorCycleResult(activeCount, 0, 0, 0, 0, 0, effectiveExpectedIntervalSeconds);
        }

        // Persist updated expected reporting interval so A01 AbnormalFrequency reflects actual round-robin cadence.
        var cadenceUpdated = false;
        foreach (var meter in selectedMeters)
        {
            if (meter.ExpectedReportingIntervalSeconds != effectiveExpectedIntervalSeconds)
            {
                meter.ExpectedReportingIntervalSeconds = effectiveExpectedIntervalSeconds;
                cadenceUpdated = true;
            }
        }

        if (cadenceUpdated)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var businessTimeZone = await ResolveBusinessTimeZoneAsync(cancellationToken);

        var selectedMeterIds = selectedMeters.Select(m => m.MeterId).ToList();
        var latestReadingsByMeter = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => selectedMeterIds.Contains(r.MeterId))
            .GroupBy(r => r.MeterId)
            .Select(g => g
                .OrderByDescending(r => r.ReadingTime)
                .ThenByDescending(r => r.ReadingId)
                .Select(r => new LatestReadingSnapshot(r.MeterId, r.ReadingTime, r.ReadingValue))
                .First())
            .ToDictionaryAsync(x => x.MeterId, cancellationToken);

        var nowUtc = NormalizeUtc(timeProvider.GetUtcNow().UtcDateTime);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(nowUtc, businessTimeZone);

        // Pre-compute deterministic/random decisions before bounded concurrent execution
        // so ISimulatorRandomSource is never accessed concurrently across threads.
        var workItems = new List<PlannedMeterSimulation>(selectedMeters.Count);
        var skippedGapCount = 0;

        foreach (var meter in selectedMeters)
        {
            if (_options.EnableGaps && randomSource.NextDouble() < _options.GapProbability)
            {
                skippedGapCount++;
                continue;
            }

            latestReadingsByMeter.TryGetValue(meter.MeterId, out var latestReading);
            if (latestReading is not null && nowUtc <= NormalizeUtc(latestReading.ReadingTime))
            {
                skippedGapCount++;
                continue;
            }

            var effectiveElapsedSeconds = ComputeBoundedElapsedSeconds(
                nowUtc,
                latestReading?.ReadingTime,
                effectiveExpectedIntervalSeconds,
                _options.MaxElapsedGapSeconds);

            var (powerKw, isSpike) = ComputeInstantaneousPowerKw(meter.TariffCategory, localNow.Hour);
            var intervalConsumption = Math.Round(
                powerKw * (effectiveElapsedSeconds / 3600m),
                6,
                MidpointRounding.AwayFromZero);

            var baseline = latestReading?.ReadingValue
                ?? meter.LastReading
                ?? (1000m + (meter.MeterId * 25m));

            var newReadingValue = Math.Round(baseline + intervalConsumption, 6, MidpointRounding.AwayFromZero);
            var notes = isSpike
                ? $"Simulated SmartMeter interval (spike, {powerKw:0.##} kW)"
                : $"Simulated SmartMeter interval ({powerKw:0.##} kW)";

            workItems.Add(new PlannedMeterSimulation(
                meter.MeterId,
                meter.MeterNumber,
                new IngestReadingCommand(
                    MeterId: meter.MeterId,
                    ReadingTimeUtc: nowUtc,
                    ReadingValue: newReadingValue,
                    IntervalConsumption: intervalConsumption,
                    Source: "SmartMeter",
                    Notes: notes,
                    AllowReset: false)));
        }

        var ingestedCount = 0;
        var duplicateCount = 0;
        var failedCount = 0;

        using var concurrencyGate = new SemaphoreSlim(Math.Max(1, _options.MaxConcurrency));
        var tasks = workItems.Select(async item =>
        {
            await concurrencyGate.WaitAsync(cancellationToken);
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var ingestor = scope.ServiceProvider.GetRequiredService<IMeterReadingIngestor>();
                var result = await ingestor.IngestAsync(item.Command, cancellationToken);

                if (!result.Accepted)
                {
                    Interlocked.Increment(ref failedCount);
                    logger.LogWarning(
                        "Simulator ingestion rejected for MeterId={MeterId} ({MeterNumber}): {Reason}",
                        item.MeterId,
                        item.MeterNumber,
                        result.RejectionReason);
                }
                else if (result.DuplicateIgnored)
                {
                    Interlocked.Increment(ref duplicateCount);
                }
                else
                {
                    Interlocked.Increment(ref ingestedCount);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                Interlocked.Increment(ref failedCount);
                logger.LogError(
                    ex,
                    "Simulator ingestion threw an unhandled error for MeterId={MeterId} ({MeterNumber}).",
                    item.MeterId,
                    item.MeterNumber);
            }
            finally
            {
                concurrencyGate.Release();
            }
        });

        await Task.WhenAll(tasks);

        return new SimulatorCycleResult(
            ActiveMeterCount: activeCount,
            SelectedCount: selectedMeters.Count,
            IngestedCount: ingestedCount,
            DuplicateCount: duplicateCount,
            SkippedGapCount: skippedGapCount,
            FailedCount: failedCount,
            EffectiveExpectedReportingIntervalSeconds: effectiveExpectedIntervalSeconds);
    }

    private async Task<List<Domain.Entities.Meter>> SelectActiveMetersAsync(
        int batchLimit,
        CancellationToken cancellationToken)
    {
        if (_options.MeterSelectionStrategy != MeterSelectionStrategy.RoundRobin)
        {
            return await dbContext.Meters
                .Where(m => m.Status == "Active")
                .OrderBy(m => m.MeterId)
                .Take(batchLimit)
                .ToListAsync(cancellationToken);
        }

        var cursorId = cursor.GetCursor();
        var selected = await dbContext.Meters
            .Where(m => m.Status == "Active" && m.MeterId > cursorId)
            .OrderBy(m => m.MeterId)
            .Take(batchLimit)
            .ToListAsync(cancellationToken);

        if (selected.Count < batchLimit && cursorId > 0)
        {
            var remaining = batchLimit - selected.Count;
            var alreadySelected = selected.Select(m => m.MeterId).ToHashSet();

            var wrapAround = await dbContext.Meters
                .Where(m => m.Status == "Active" && m.MeterId <= cursorId && !alreadySelected.Contains(m.MeterId))
                .OrderBy(m => m.MeterId)
                .Take(remaining)
                .ToListAsync(cancellationToken);

            selected.AddRange(wrapAround);
        }

        if (selected.Count > 0)
        {
            cursor.SetCursor(selected[^1].MeterId);
        }

        return selected;
    }

    private async Task<TimeZoneInfo> ResolveBusinessTimeZoneAsync(CancellationToken cancellationToken)
    {
        var configuredTimeZone = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => e.TimeZone)
            .FirstOrDefaultAsync(cancellationToken);

        if (!string.IsNullOrWhiteSpace(configuredTimeZone))
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(configuredTimeZone.Trim());
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return ReportingTimeHelper.IstTimeZone;
    }

    private static decimal ComputeBoundedElapsedSeconds(
        DateTime nowUtc,
        DateTime? latestReadingUtc,
        int effectiveExpectedIntervalSeconds,
        int maxElapsedGapSeconds)
    {
        var boundedFallback = Math.Max(1m, Math.Min(effectiveExpectedIntervalSeconds, maxElapsedGapSeconds));
        if (!latestReadingUtc.HasValue)
        {
            return boundedFallback;
        }

        var rawSeconds = (decimal)(nowUtc - NormalizeUtc(latestReadingUtc.Value)).TotalSeconds;
        if (rawSeconds <= 0m)
        {
            return 1m;
        }

        return rawSeconds > maxElapsedGapSeconds ? boundedFallback : rawSeconds;
    }

    private (decimal PowerKw, bool IsSpike) ComputeInstantaneousPowerKw(string? tariffCategory, int localHour)
    {
        var category = tariffCategory?.Trim().ToLowerInvariant();

        var (baseKw, todFactor) = category switch
        {
            "commercial" => (3.20m, localHour switch
            {
                >= 0 and <= 6 => 0.25m,
                >= 7 and <= 8 => 0.80m,
                >= 9 and <= 18 => 1.50m,
                >= 19 and <= 21 => 0.90m,
                _ => 0.35m
            }),
            "industrial" => (7.50m, localHour switch
            {
                >= 0 and <= 5 => 0.80m,
                >= 6 and <= 18 => 1.20m,
                _ => 0.95m
            }),
            _ => (1.10m, localHour switch
            {
                >= 0 and <= 5 => 0.38m,
                >= 6 and <= 9 => 1.35m,
                >= 10 and <= 16 => 0.85m,
                >= 17 and <= 22 => 1.65m,
                _ => 0.60m
            })
        };

        var variationSample = (decimal)randomSource.NextDouble();
        var variationFactor = 1m + (((variationSample * 2m) - 1m) * _options.RandomVariationPercent);

        var isSpike = _options.EnableSpikes && randomSource.NextDouble() < _options.SpikeProbability;
        var spikeFactor = 1m;
        if (isSpike)
        {
            var spikeSample = (decimal)randomSource.NextDouble();
            spikeFactor = _options.SpikeMultiplierMin +
                (spikeSample * (_options.SpikeMultiplierMax - _options.SpikeMultiplierMin));
        }

        var powerKw = Math.Max(0.05m, baseKw * todFactor * variationFactor * spikeFactor);
        return (powerKw, isSpike);
    }

    private static DateTime NormalizeUtc(DateTime dt) =>
        dt.Kind == DateTimeKind.Utc ? dt : DateTime.SpecifyKind(dt, DateTimeKind.Utc);

    private sealed record LatestReadingSnapshot(int MeterId, DateTime ReadingTime, decimal ReadingValue);

    private sealed record PlannedMeterSimulation(int MeterId, string MeterNumber, IngestReadingCommand Command);
}
