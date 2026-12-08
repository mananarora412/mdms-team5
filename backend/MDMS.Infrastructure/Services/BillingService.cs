using MDMS.Application.Billing;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Transactional meter-level monthly bill generation service (M06.2).
/// Reuses M06.1 tariff, period, consumption aggregation, and daily cost allocation services.
/// </summary>
public sealed class BillingService(
    MdmsDbContext dbContext,
    ITariffCalculator tariffCalculator,
    ITariffSnapshotProvider snapshotProvider,
    IBillingConsumptionAggregator consumptionAggregator,
    IAuditWriter auditWriter,
    IBusinessEventPublisher businessEventPublisher,
    TimeProvider timeProvider,
    ILogger<BillingService> logger,
    IRealtimeNotifier? realtimeNotifier = null) : IBillingService
{
    public const int MaxMetersPerBatch = 50;
    public const int MaxRequestedMeterIds = 500;

    public async Task<GenerateBillsResponse> GenerateMonthlyBillsAsync(
        GenerateBillsRequest request,
        int? actorUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (!BillingPeriodHelper.TryParseBillingMonth(request.BillingMonth, out var billingMonth))
        {
            throw new ArgumentException("BillingMonth must be in yyyy-MM format.", nameof(request));
        }

        List<int>? requestedMeterIds = null;
        if (request.MeterIds is not null)
        {
            if (request.MeterIds.Count == 0)
            {
                throw new ArgumentException("MeterIds cannot be empty when provided.", nameof(request));
            }

            if (request.MeterIds.Count > MaxRequestedMeterIds)
            {
                throw new ArgumentException($"At most {MaxRequestedMeterIds} meters can be requested per billing run.", nameof(request));
            }

            var seen = new HashSet<int>();
            requestedMeterIds = new List<int>(request.MeterIds.Count);
            foreach (var meterId in request.MeterIds)
            {
                if (meterId <= 0)
                {
                    throw new ArgumentException("All MeterIds must be positive integers.", nameof(request));
                }

                if (!seen.Add(meterId))
                {
                    throw new ArgumentException($"Duplicate meter ID '{meterId}' is not allowed.", nameof(request));
                }

                requestedMeterIds.Add(meterId);
            }
        }

        var (tariffSnapshot, currency, timeZoneId) = await snapshotProvider.GetActiveBillingContextAsync(cancellationToken);
        var businessTimeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(timeZoneId);
        var period = BillingPeriodHelper.GetPeriod(billingMonth, businessTimeZone);

        // Validate active tariff configuration before processing any meter.
        _ = tariffCalculator.Calculate(0m, tariffSnapshot);

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        if (!BillingPeriodHelper.IsPeriodCompleted(billingMonth, utcNow, businessTimeZone))
        {
            throw new InvalidOperationException(
                $"Billing month '{billingMonth:yyyy-MM}' has not completed yet in business timezone '{businessTimeZone.Id}'.");
        }

        var snapshotJson = TariffSnapshotDocument.Serialize(tariffSnapshot, currency);
        var skippedItems = new List<GenerateBillsSkippedItem>();
        var generatedCount = 0;

        List<CandidateMeter> candidates;
        if (requestedMeterIds is not null)
        {
            var foundMeters = await dbContext.Meters
                .AsNoTracking()
                .Where(m => requestedMeterIds.Contains(m.MeterId))
                .OrderBy(m => m.MeterId)
                .Select(m => new CandidateMeter(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Status))
                .ToListAsync(cancellationToken);

            var foundById = foundMeters.ToDictionary(m => m.MeterId);
            candidates = new List<CandidateMeter>(foundMeters.Count);
            foreach (var requestedId in requestedMeterIds)
            {
                if (foundById.TryGetValue(requestedId, out var meter))
                {
                    candidates.Add(meter);
                }
                else
                {
                    skippedItems.Add(new GenerateBillsSkippedItem(requestedId, string.Empty, "Meter not found."));
                }
            }
        }
        else
        {
            // Include active meters and any deactivated/historical meter that recorded consumption in the period.
            candidates = await dbContext.Meters
                .AsNoTracking()
                .Where(m => m.Status == "Active"
                    || dbContext.MeterReadings.Any(r =>
                        r.MeterId == m.MeterId
                        && r.ReadingTime >= period.PeriodStartUtc
                        && r.ReadingTime < period.PeriodEndExclusiveUtc))
                .OrderBy(m => m.MeterId)
                .Select(m => new CandidateMeter(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Status))
                .ToListAsync(cancellationToken);
        }

        if (candidates.Count == 0)
        {
            return new GenerateBillsResponse(
                BillingMonth: billingMonth.ToString("yyyy-MM"),
                TariffMode: tariffSnapshot.Mode.ToString(),
                DryRun: request.DryRun,
                GeneratedCount: 0,
                SkippedCount: skippedItems.Count,
                SkippedItems: skippedItems);
        }

        var candidateIds = candidates.Select(c => c.MeterId).ToList();
        var existingBillMeterIds = await dbContext.Bills
            .AsNoTracking()
            .Where(b => candidateIds.Contains(b.MeterId) && b.BillingMonth == billingMonth)
            .Select(b => b.MeterId)
            .ToHashSetAsync(cancellationToken);

        var eligibleCandidates = new List<CandidateMeter>(candidates.Count);
        foreach (var candidate in candidates)
        {
            if (existingBillMeterIds.Contains(candidate.MeterId))
            {
                skippedItems.Add(new GenerateBillsSkippedItem(
                    candidate.MeterId,
                    candidate.MeterNumber,
                    $"Bill already exists for {billingMonth:yyyy-MM}."));
                continue;
            }

            eligibleCandidates.Add(candidate);
        }

        var batchCorrelationId = Guid.NewGuid();

        foreach (var batch in eligibleCandidates.Chunk(MaxMetersPerBatch))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var batchIds = batch.Select(m => m.MeterId).ToList();
            var consumptionMap = await consumptionAggregator.AggregateMetersMonthAsync(batchIds, billingMonth, cancellationToken);

            foreach (var meter in batch)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (!consumptionMap.TryGetValue(meter.MeterId, out var consumption))
                {
                    skippedItems.Add(new GenerateBillsSkippedItem(meter.MeterId, meter.MeterNumber, "Meter aggregation unavailable."));
                    continue;
                }

                if (!consumption.HasUsableReadings)
                {
                    var reason = consumption.CoverageStatus == ConsumptionCoverageStatus.NewlyCommissionedNoReadings
                        ? $"Newly commissioned meter has no usable readings for {billingMonth:yyyy-MM}."
                        : $"No usable readings found for {billingMonth:yyyy-MM}.";
                    skippedItems.Add(new GenerateBillsSkippedItem(meter.MeterId, meter.MeterNumber, reason));
                    continue;
                }

                var tariffResult = tariffCalculator.Calculate(consumption.TotalConsumption, tariffSnapshot);
                var allocation = DailyCostAllocator.Allocate(consumption.DailyBreakdown, tariffResult, lateFee: 0m);

                if (request.DryRun)
                {
                    generatedCount++;
                    continue;
                }

                var persistResult = await PersistMeterBillAsync(
                    meter: meter,
                    period: period,
                    consumption: consumption,
                    tariffSnapshot: tariffSnapshot,
                    snapshotJson: snapshotJson,
                    currency: currency,
                    tariffResult: tariffResult,
                    allocation: allocation,
                    actorUserId: actorUserId,
                    correlationId: batchCorrelationId,
                    cancellationToken: cancellationToken);

                if (persistResult.Generated)
                {
                    generatedCount++;
                }
                else
                {
                    skippedItems.Add(new GenerateBillsSkippedItem(
                        meter.MeterId,
                        meter.MeterNumber,
                        persistResult.SkipReason ?? "Skipped."));
                }
            }
        }

        return new GenerateBillsResponse(
            BillingMonth: billingMonth.ToString("yyyy-MM"),
            TariffMode: tariffSnapshot.Mode.ToString(),
            DryRun: request.DryRun,
            GeneratedCount: generatedCount,
            SkippedCount: skippedItems.Count,
            SkippedItems: skippedItems);
    }

    public Task<int> ProcessOverdueBillsAsync(CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("Automated overdue bill processing is scheduled for M06.3.");

    private async Task<(bool Generated, string? SkipReason)> PersistMeterBillAsync(
        CandidateMeter meter,
        BillingPeriodInfo period,
        MeterMonthlyConsumptionResult consumption,
        TariffConfigSnapshot tariffSnapshot,
        string snapshotJson,
        string currency,
        TariffCalculationResult tariffResult,
        DailyCostAllocationResult allocation,
        int? actorUserId,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        var generatedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        Bill bill;

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            bill = new Bill
            {
                MeterId = meter.MeterId,
                UserId = meter.OwnerUserId,
                BillingMonth = period.BillingMonth,
                BillingPeriodStart = period.PeriodStartDate,
                BillingPeriodEnd = period.PeriodEndDate,
                TotalConsumption = consumption.TotalConsumption,
                TariffMode = tariffSnapshot.Mode.ToString(),
                TariffSnapshotJson = snapshotJson,
                EnergyCharge = tariffResult.EnergyCharge,
                FixedCharge = tariffResult.FixedCharge,
                TaxAmount = tariffResult.TaxAmount,
                LateFee = 0.00m,
                TotalAmount = tariffResult.TotalAmount,
                Currency = currency,
                DueDate = period.DueDate,
                Status = "Pending",
                PaidOn = null,
                CreatedAt = generatedAtUtc,
                GeneratedAtUtc = generatedAtUtc,
                LateFeeAppliedAtUtc = null,
                ConcurrencyStamp = Guid.NewGuid()
            };

            foreach (var day in allocation.Days)
            {
                bill.BillDays.Add(new BillDay
                {
                    ReadingDate = day.ReadingDate,
                    MeterReading = day.MeterReading,
                    Consumption = day.Consumption,
                    Cost = day.Cost
                });
            }

            dbContext.Bills.Add(bill);
            await dbContext.SaveChangesAsync(cancellationToken);

            var eventId = $"bill-generated:{bill.BillId}";
            businessEventPublisher.Stage(new BusinessEventEnvelope<BillGeneratedPayload>(
                EventId: eventId,
                EventType: "BillGenerated",
                SchemaVersion: 1,
                OccurredAtUtc: generatedAtUtc,
                CorrelationId: correlationId,
                Payload: new BillGeneratedPayload(
                    BillId: bill.BillId,
                    MeterId: bill.MeterId,
                    UserId: bill.UserId,
                    ZoneId: meter.ZoneId,
                    BillingMonth: bill.BillingMonth,
                    TotalAmount: bill.TotalAmount,
                    Currency: bill.Currency,
                    DueDate: bill.DueDate)));

            auditWriter.Add(new AuditEntry(
                ActorUserId: actorUserId,
                Action: "Billing.GenerateBill",
                Resource: $"Bill:{bill.BillId}",
                Status: "Success",
                Details: $"Generated {bill.TariffMode} bill for Meter {meter.MeterNumber} ({period.BillingMonth:yyyy-MM}), Total={bill.Currency} {bill.TotalAmount:0.00}",
                TimestampUtc: generatedAtUtc));

            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            await transaction.RollbackAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            logger.LogInformation(
                "Idempotent skip for Meter {MeterId} ({BillingMonth}): bill already exists.",
                meter.MeterId,
                period.BillingMonth.ToString("yyyy-MM"));
            return (false, $"Bill already exists for {period.BillingMonth:yyyy-MM}.");
        }
        catch (OperationCanceledException)
        {
            await transaction.RollbackAsync(CancellationToken.None);
            dbContext.ChangeTracker.Clear();
            throw;
        }
        catch (Exception ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            logger.LogError(
                ex,
                "Failed to persist bill for Meter {MeterId} ({BillingMonth}).",
                meter.MeterId,
                period.BillingMonth.ToString("yyyy-MM"));
            return (false, "Failed to persist bill due to a database error.");
        }

        if (realtimeNotifier is not null)
        {
            try
            {
                await realtimeNotifier.PublishInvalidationAsync(
                    new RealtimeInvalidationEvent(
                        EventType: "BillGenerated",
                        ScopeType: "User",
                        ScopeId: bill.UserId,
                        EntityId: bill.BillId,
                        OccurredAtUtc: generatedAtUtc,
                        CorrelationId: correlationId),
                    cancellationToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(ex, "Post-commit realtime invalidation failed for Bill {BillId}.", bill.BillId);
            }
        }

        return (true, null);
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };

    private sealed record CandidateMeter(
        int MeterId,
        string MeterNumber,
        int OwnerUserId,
        int ZoneId,
        string Status);
}
