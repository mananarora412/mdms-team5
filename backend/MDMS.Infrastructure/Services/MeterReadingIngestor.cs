using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Reusable, transactionally serialized ingestion service for smart meter readings (M05).
/// Acquires a per-meter PostgreSQL row lock (SELECT ... FOR UPDATE) to guarantee monotonic
/// cumulative continuity, exact decimal(16,6) interval consumption, duplicate idempotency,
/// and atomic Meter.LastReading updates.
/// </summary>
public sealed class MeterReadingIngestor(
    MdmsDbContext dbContext,
    ILogger<MeterReadingIngestor> logger,
    IAlertEvaluator? alertEvaluator = null,
    IRealtimeNotifier? realtimeNotifier = null) : IMeterReadingIngestor
{
    private const decimal MaxDecimal16Scale6 = 9_999_999_999.999999m;
    private const decimal DeltaTolerance = 0.000001m;

    public async Task<ReadingIngestionResult> IngestAsync(
        IngestReadingCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (command.MeterId <= 0)
        {
            return Reject("MeterId must be a positive integer.");
        }

        if (string.IsNullOrWhiteSpace(command.Source))
        {
            return Reject("Reading source is required.");
        }

        var source = command.Source.Trim();
        if (source.Length > 50)
        {
            return Reject("Reading source cannot exceed 50 characters.");
        }

        var notes = string.IsNullOrWhiteSpace(command.Notes) ? null : command.Notes.Trim();
        if (notes is not null && notes.Length > 300)
        {
            return Reject("Reading notes cannot exceed 300 characters.");
        }

        if (!TryNormalizeUtc(command.ReadingTimeUtc, out var readingTimeUtc))
        {
            return Reject("ReadingTimeUtc is invalid.");
        }

        if (!command.ReadingValue.HasValue && !command.IntervalConsumption.HasValue)
        {
            return Reject("Either ReadingValue or IntervalConsumption must be provided.");
        }

        decimal? roundedReadingValue = null;
        if (command.ReadingValue.HasValue)
        {
            if (command.ReadingValue.Value < 0m)
            {
                return Reject("ReadingValue cannot be negative.");
            }

            roundedReadingValue = Round6(command.ReadingValue.Value);
            if (roundedReadingValue.Value > MaxDecimal16Scale6)
            {
                return Reject("ReadingValue exceeds decimal(16,6) maximum.");
            }
        }

        decimal? roundedIntervalConsumption = null;
        if (command.IntervalConsumption.HasValue)
        {
            if (command.IntervalConsumption.Value < 0m)
            {
                return Reject("IntervalConsumption cannot be negative.");
            }

            roundedIntervalConsumption = Round6(command.IntervalConsumption.Value);
            if (roundedIntervalConsumption.Value > MaxDecimal16Scale6)
            {
                return Reject("IntervalConsumption exceeds decimal(16,6) maximum.");
            }
        }

        Meter? lockedMeter;
        MeterReading persistedReading;

        await using (var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            // Per-meter PostgreSQL row lock serializes concurrent ingestion for the same meter
            // without blocking unrelated meters.
            lockedMeter = await dbContext.Meters
                .FromSqlInterpolated($"SELECT * FROM \"Meters\" WHERE \"MeterId\" = {command.MeterId} FOR UPDATE")
                .FirstOrDefaultAsync(cancellationToken);

            if (lockedMeter is null)
            {
                return Reject($"Meter {command.MeterId} was not found.");
            }

            if (!string.Equals(lockedMeter.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return Reject($"Meter {lockedMeter.MeterNumber} is not active (status: {lockedMeter.Status}).");
            }

            var existingAtTime = await dbContext.MeterReadings
                .AsNoTracking()
                .FirstOrDefaultAsync(
                    r => r.MeterId == command.MeterId && r.ReadingTime == readingTimeUtc,
                    cancellationToken);

            if (existingAtTime is not null)
            {
                var isSameSource = string.Equals(existingAtTime.Source, source, StringComparison.Ordinal);
                var isSameValue = !roundedReadingValue.HasValue || existingAtTime.ReadingValue == roundedReadingValue.Value;
                var isSameConsumption = !roundedIntervalConsumption.HasValue
                    || existingAtTime.Consumption == roundedIntervalConsumption.Value;

                if (isSameSource && isSameValue && isSameConsumption)
                {
                    return new ReadingIngestionResult(
                        Accepted: true,
                        DuplicateIgnored: true,
                        ReadingId: existingAtTime.ReadingId,
                        ResultingReadingValue: existingAtTime.ReadingValue,
                        IntervalConsumption: existingAtTime.Consumption);
                }

                return Reject($"Conflicting reading already exists for meter {command.MeterId} at {readingTimeUtc:O}.");
            }

            var latestReading = await dbContext.MeterReadings
                .AsNoTracking()
                .Where(r => r.MeterId == command.MeterId)
                .OrderByDescending(r => r.ReadingTime)
                .ThenByDescending(r => r.ReadingId)
                .FirstOrDefaultAsync(cancellationToken);

            if (latestReading is not null && readingTimeUtc < latestReading.ReadingTime)
            {
                return Reject(
                    $"Out-of-order reading rejected: {readingTimeUtc:O} precedes latest committed reading {latestReading.ReadingTime:O}.");
            }

            var resolution = ResolveReadingAndConsumption(
                lockedMeter,
                latestReading,
                roundedReadingValue,
                roundedIntervalConsumption,
                command.AllowReset);

            if (!resolution.Success)
            {
                return Reject(resolution.Error!);
            }

            persistedReading = new MeterReading
            {
                MeterId = lockedMeter.MeterId,
                ReadingTime = readingTimeUtc,
                ReadingValue = resolution.ReadingValue,
                Consumption = resolution.Consumption,
                Source = source,
                Notes = notes
            };

            dbContext.MeterReadings.Add(persistedReading);
            lockedMeter.LastReading = resolution.ReadingValue;

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        await NotifyPostCommitAsync(lockedMeter, persistedReading, cancellationToken);

        return new ReadingIngestionResult(
            Accepted: true,
            DuplicateIgnored: false,
            ReadingId: persistedReading.ReadingId,
            ResultingReadingValue: persistedReading.ReadingValue,
            IntervalConsumption: persistedReading.Consumption);
    }

    private async Task NotifyPostCommitAsync(
        Meter meter,
        MeterReading reading,
        CancellationToken cancellationToken)
    {
        if (alertEvaluator is not null)
        {
            try
            {
                var batch = new ReadingEvaluationBatch(
                    MeterId: meter.MeterId,
                    ZoneId: meter.ZoneId,
                    OwnerUserId: meter.OwnerUserId,
                    FromExclusiveReadingId: meter.LastAlertEvaluatedReadingId ?? 0L,
                    ToInclusiveReadingId: reading.ReadingId,
                    LatestReadingTimeUtc: reading.ReadingTime);

                await alertEvaluator.EvaluateBatchAsync(batch, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                // Checkpoint (LastAlertEvaluatedReadingId) remains un-advanced so A01 recovery can re-evaluate safely.
                logger.LogWarning(
                    ex,
                    "Post-commit alert evaluation failed for MeterId={MeterId}, ReadingId={ReadingId}.",
                    meter.MeterId,
                    reading.ReadingId);
            }
        }

        if (realtimeNotifier is not null)
        {
            var correlationId = Guid.NewGuid();
            try
            {
                await realtimeNotifier.PublishInvalidationAsync(
                    new RealtimeInvalidationEvent(
                        EventType: RealtimeConstants.EventTypes.ReadingIngested,
                        ScopeType: RealtimeConstants.Scopes.Meter,
                        ScopeId: meter.ZoneId,
                        EntityId: reading.ReadingId,
                        OccurredAtUtc: reading.ReadingTime,
                        CorrelationId: correlationId),
                    cancellationToken);

                if (meter.OwnerUserId > 0)
                {
                    await realtimeNotifier.PublishInvalidationAsync(
                        new RealtimeInvalidationEvent(
                            EventType: RealtimeConstants.EventTypes.ReadingIngested,
                            ScopeType: RealtimeConstants.Scopes.User,
                            ScopeId: meter.OwnerUserId,
                            EntityId: reading.ReadingId,
                            OccurredAtUtc: reading.ReadingTime,
                            CorrelationId: correlationId),
                        cancellationToken);
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Post-commit realtime invalidation failed for MeterId={MeterId}, ReadingId={ReadingId}.",
                    meter.MeterId,
                    reading.ReadingId);
            }
        }
    }

    private static (bool Success, decimal ReadingValue, decimal Consumption, string? Error) ResolveReadingAndConsumption(
        Meter meter,
        MeterReading? latestReading,
        decimal? requestedReadingValue,
        decimal? requestedIntervalConsumption,
        bool allowReset)
    {
        if (latestReading is not null)
        {
            if (requestedReadingValue.HasValue)
            {
                var newReadingValue = requestedReadingValue.Value;
                if (newReadingValue < latestReading.ReadingValue)
                {
                    if (!allowReset)
                    {
                        return (false, 0m, 0m,
                            $"Cumulative reading decreased from {latestReading.ReadingValue:0.######} to {newReadingValue:0.######} without AllowReset.");
                    }

                    var resetConsumption = requestedIntervalConsumption ?? 0m;
                    return (true, newReadingValue, resetConsumption, null);
                }

                var delta = Round6(newReadingValue - latestReading.ReadingValue);
                if (requestedIntervalConsumption.HasValue
                    && Math.Abs(requestedIntervalConsumption.Value - delta) > DeltaTolerance)
                {
                    return (false, 0m, 0m,
                        $"Provided IntervalConsumption ({requestedIntervalConsumption.Value:0.######}) does not match cumulative delta ({delta:0.######}).");
                }

                return (true, newReadingValue, delta, null);
            }

            var interval = requestedIntervalConsumption!.Value;
            var computed = Round6(latestReading.ReadingValue + interval);
            if (computed > MaxDecimal16Scale6)
            {
                return (false, 0m, 0m, "Resulting ReadingValue exceeds decimal(16,6) maximum.");
            }

            return (true, computed, interval, null);
        }

        // No prior MeterReading rows exist for this meter.
        if (requestedReadingValue.HasValue)
        {
            var newReadingValue = requestedReadingValue.Value;
            if (meter.LastReading is > 0m)
            {
                if (newReadingValue < meter.LastReading.Value)
                {
                    if (!allowReset)
                    {
                        return (false, 0m, 0m,
                            $"Cumulative reading decreased from baseline {meter.LastReading.Value:0.######} to {newReadingValue:0.######} without AllowReset.");
                    }

                    var resetConsumption = requestedIntervalConsumption ?? 0m;
                    return (true, newReadingValue, resetConsumption, null);
                }

                var delta = Round6(newReadingValue - meter.LastReading.Value);
                if (requestedIntervalConsumption.HasValue
                    && Math.Abs(requestedIntervalConsumption.Value - delta) > DeltaTolerance)
                {
                    return (false, 0m, 0m,
                        $"Provided IntervalConsumption ({requestedIntervalConsumption.Value:0.######}) does not match baseline delta ({delta:0.######}).");
                }

                return (true, newReadingValue, delta, null);
            }

            // First-ever reading with no baseline: never treat initial register value as consumption.
            var initialConsumption = requestedIntervalConsumption ?? 0m;
            if (initialConsumption > newReadingValue)
            {
                return (false, 0m, 0m, "Initial IntervalConsumption cannot exceed initial cumulative ReadingValue.");
            }

            return (true, newReadingValue, initialConsumption, null);
        }

        if (meter.LastReading is > 0m)
        {
            var interval = requestedIntervalConsumption!.Value;
            var computed = Round6(meter.LastReading.Value + interval);
            if (computed > MaxDecimal16Scale6)
            {
                return (false, 0m, 0m, "Resulting ReadingValue exceeds decimal(16,6) maximum.");
            }

            return (true, computed, interval, null);
        }

        return (false, 0m, 0m, "Cannot ingest interval consumption for a meter without an existing cumulative baseline.");
    }

    private static bool TryNormalizeUtc(DateTime input, out DateTime utc)
    {
        if (input == default || input == DateTime.MinValue || input == DateTime.MaxValue || input.Year < 2000)
        {
            utc = default;
            return false;
        }

        utc = input.Kind switch
        {
            DateTimeKind.Utc => input,
            DateTimeKind.Local => input.ToUniversalTime(),
            _ => DateTime.SpecifyKind(input, DateTimeKind.Utc)
        };

        return true;
    }

    private static decimal Round6(decimal value) =>
        Math.Round(value, 6, MidpointRounding.AwayFromZero);

    private static ReadingIngestionResult Reject(string reason) =>
        new(Accepted: false, DuplicateIgnored: false, ReadingId: null, ResultingReadingValue: null, IntervalConsumption: null, RejectionReason: reason);
}
