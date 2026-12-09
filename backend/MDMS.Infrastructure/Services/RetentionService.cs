using MDMS.Application.Billing;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Application.Retention;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

/// <summary>Runs read-only retention previews and bounded, rerunnable cleanup under a PostgreSQL advisory lock.</summary>
public sealed class RetentionService(
    MdmsDbContext dbContext,
    IAuditWriter auditWriter,
    TimeProvider timeProvider,
    IOptions<RetentionSchedulerOptions> schedulerOptions) : IRetentionService
{
    // Shared by API and Worker processes through PostgreSQL transaction-scoped advisory locking.
    private const long AdvisoryLockKey = 5521701849022813268;
    private readonly int _batchSize = schedulerOptions.Value.BatchSize;

    public async Task<RetentionRunResultDto> RunAsync(
        bool dryRun,
        int? actorUserId,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var lockAcquired = await dbContext.Database
            .SqlQueryRaw<bool>($"SELECT pg_try_advisory_xact_lock({AdvisoryLockKey}) AS \"Value\"")
            .SingleAsync(cancellationToken);
        if (!lockAcquired)
        {
            throw new RetentionExecutionInProgressException();
        }

        var setting = await dbContext.EnterpriseSettings
            .OrderBy(x => x.SettingId)
            .FirstOrDefaultAsync(cancellationToken);
        if (setting is null)
        {
            throw new InvalidOperationException("Retention cannot run because enterprise retention settings are not configured.");
        }

        var dataDays = IsValid(setting.DataRetentionPeriod) ? setting.DataRetentionPeriod : null;
        var auditDays = IsValid(setting.AuditLogRetention) ? setting.AuditLogRetention : null;
        DateTime? dataCutoff = dataDays.HasValue ? RetentionPolicyHelper.ComputeUtcCutoff(nowUtc, dataDays.Value) : null;
        DateTime? auditCutoff = auditDays.HasValue ? RetentionPolicyHelper.ComputeUtcCutoff(nowUtc, auditDays.Value) : null;
        var activeBillingStart = RetentionPolicyHelper.ComputeActiveBillingPeriodStartUtc(nowUtc, setting.TimeZone);
        var timeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(setting.TimeZone);

        var oldReadingCount = dataCutoff.HasValue
            ? await dbContext.MeterReadings.CountAsync(r => r.ReadingTime < dataCutoff.Value, cancellationToken)
            : 0;
        var readingsAffected = 0;
        var readingCursor = 0L;
        ReadingBatch readingBatch;
        do
        {
            readingBatch = await ReadEligibleReadingBatchAsync(dataCutoff, activeBillingStart, timeZone, cancellationToken, readingCursor);
            readingsAffected += readingBatch.Eligible.Count;
            if (!dryRun)
            {
                if (readingBatch.Eligible.Count > 0)
                {
                    dbContext.MeterReadings.RemoveRange(readingBatch.Eligible);
                    await dbContext.SaveChangesAsync(cancellationToken);
                }
            }

            readingCursor = readingBatch.LastScannedId;
        } while (readingBatch.HasMore);

        var auditLogsAffected = 0;
        if (auditCutoff.HasValue)
        {
            var logBatch = await dbContext.AuditLogs
                .Where(log => log.Timestamp.HasValue && log.Timestamp.Value < auditCutoff.Value)
                .OrderBy(log => log.LogId)
                .Take(_batchSize)
                .ToListAsync(cancellationToken);

            while (logBatch.Count > 0)
            {
                auditLogsAffected += logBatch.Count;
                if (!dryRun)
                {
                    dbContext.AuditLogs.RemoveRange(logBatch);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    logBatch = await dbContext.AuditLogs
                        .Where(log => log.Timestamp.HasValue && log.Timestamp.Value < auditCutoff.Value)
                        .OrderBy(log => log.LogId)
                        .Take(_batchSize)
                        .ToListAsync(cancellationToken);
                }
                else
                {
                    var lastId = logBatch[^1].LogId;
                    logBatch = await dbContext.AuditLogs
                        .Where(log => log.Timestamp.HasValue && log.Timestamp.Value < auditCutoff.Value && log.LogId > lastId)
                        .OrderBy(log => log.LogId)
                        .Take(_batchSize)
                        .ToListAsync(cancellationToken);
                }
            }
        }

        var preservedForBilling = Math.Max(0, oldReadingCount - readingsAffected);
        var completedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        var summary = $"{(dryRun ? "Dry run" : "Cleanup")} completed: {readingsAffected} meter readings and {auditLogsAffected} audit logs {(dryRun ? "eligible" : "deleted")}; {preservedForBilling} old readings preserved.";
        if (!dryRun)
        {
            setting.LastRetentionRunAtUtc = completedAtUtc;
            setting.LastRetentionSummary = RetentionPolicyHelper.TruncateSummary(summary);
            auditWriter.Add(new AuditEntry(
                actorUserId,
                "Retention.Execute",
                "RetentionPolicy",
                "Success",
                $"Deleted readings={readingsAffected}; auditLogs={auditLogsAffected}; preservedReadings={preservedForBilling}.",
                completedAtUtc));
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        return new RetentionRunResultDto(
            dryRun,
            readingsAffected,
            auditLogsAffected,
            preservedForBilling,
            completedAtUtc,
            summary,
            dataCutoff,
            auditCutoff,
            dataDays,
            auditDays,
            actorUserId);
    }

    private async Task<ReadingBatch> ReadEligibleReadingBatchAsync(
        DateTime? cutoff,
        DateTime activeBillingStart,
        TimeZoneInfo timeZone,
        CancellationToken cancellationToken,
        long afterReadingId = 0)
    {
        if (!cutoff.HasValue)
        {
            return new ReadingBatch([], afterReadingId, false);
        }

        var candidates = await dbContext.MeterReadings
            .Where(reading => reading.ReadingId > afterReadingId
                && reading.ReadingTime < cutoff.Value
                && reading.ReadingTime < activeBillingStart
                && dbContext.MeterReadings.Any(later => later.MeterId == reading.MeterId && later.ReadingTime > reading.ReadingTime)
                && dbContext.MeterReadings.Any(boundary => boundary.MeterId == reading.MeterId
                    && boundary.ReadingTime < activeBillingStart
                    && boundary.ReadingTime > reading.ReadingTime)
                && !dbContext.Meters.Any(meter => meter.LastAlertEvaluatedReadingId == reading.ReadingId))
            .OrderBy(reading => reading.ReadingId)
            .Take(_batchSize)
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return new ReadingBatch([], afterReadingId, false);
        }

        // Keep historical readings when their local business month has not been billed yet.
        var billingPeriods = candidates
            .Select(reading =>
            {
                var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(reading.ReadingTime, DateTimeKind.Utc), timeZone);
                return (reading.MeterId, Month: new DateOnly(local.Year, local.Month, 1));
            })
            .Distinct()
            .ToArray();
        var meterIds = billingPeriods.Select(period => period.MeterId).Distinct().ToArray();
        var months = billingPeriods.Select(period => period.Month).Distinct().ToArray();
        var billedPeriods = await dbContext.Bills.AsNoTracking()
            .Where(bill => meterIds.Contains(bill.MeterId) && months.Contains(bill.BillingMonth))
            .Select(bill => new { bill.MeterId, bill.BillingMonth })
            .ToListAsync(cancellationToken);
        var billedKeys = billedPeriods.Select(period => (period.MeterId, period.BillingMonth)).ToHashSet();

        var eligible = candidates.Where(reading =>
        {
            var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(reading.ReadingTime, DateTimeKind.Utc), timeZone);
            return billedKeys.Contains((reading.MeterId, new DateOnly(local.Year, local.Month, 1)));
        }).ToList();
        return new ReadingBatch(eligible, candidates[^1].ReadingId, candidates.Count == _batchSize);
    }

    private sealed record ReadingBatch(List<MeterReading> Eligible, long LastScannedId, bool HasMore);

    private static bool IsValid(int? days) => days is >= RetentionPolicyHelper.MinRetentionDays and <= RetentionPolicyHelper.MaxRetentionDays;
}
