using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Atomically claims and dispatches durable BusinessEvents from PostgreSQL with bounded retries
/// and lease-expiration recovery (S01).
/// </summary>
public sealed class BusinessEventProcessor(
    MdmsDbContext dbContext,
    INotificationDispatcher notificationDispatcher,
    IOptions<BusinessEventOptions> businessEventOptionsAccessor,
    TimeProvider timeProvider,
    ILogger<BusinessEventProcessor> logger) : IBusinessEventProcessor
{
    public async Task<int> ProcessPendingAsync(int batchSize, CancellationToken cancellationToken = default)
    {
        var options = businessEventOptionsAccessor.Value;
        var effectiveBatchSize = batchSize > 0 ? Math.Min(batchSize, 500) : options.BatchSize;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var leaseExpiresAtUtc = nowUtc.AddSeconds(Math.Max(10, options.LeaseSeconds));

        var claimedIds = await ClaimPendingEventIdsAsync(
            effectiveBatchSize,
            options.MaxAttempts,
            nowUtc,
            leaseExpiresAtUtc,
            cancellationToken);

        if (claimedIds.Count == 0)
        {
            return 0;
        }

        var completedCount = 0;

        foreach (var eventId in claimedIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var businessEvent = await dbContext.BusinessEvents
                .FirstOrDefaultAsync(e => e.EventId == eventId, cancellationToken);
            if (businessEvent is null)
            {
                continue;
            }

            try
            {
                await notificationDispatcher.DispatchEventAsync(
                    businessEvent.EventId,
                    businessEvent.EventType,
                    businessEvent.PayloadJson,
                    businessEvent.CorrelationId,
                    cancellationToken);

                businessEvent.Status = "Completed";
                businessEvent.ProcessedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
                businessEvent.ClaimedAtUtc = null;
                businessEvent.LeaseExpiresAtUtc = null;
                businessEvent.NextAttemptAtUtc = null;
                businessEvent.LastError = null;
                await dbContext.SaveChangesAsync(cancellationToken);

                completedCount++;
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                var failureUtc = timeProvider.GetUtcNow().UtcDateTime;
                logger.LogError(
                    ex,
                    "Failed processing BusinessEvent {EventId} ({EventType}, Attempt={Attempt}/{MaxAttempts}).",
                    businessEvent.EventId,
                    businessEvent.EventType,
                    businessEvent.AttemptCount,
                    options.MaxAttempts);

                businessEvent.ClaimedAtUtc = null;
                businessEvent.LeaseExpiresAtUtc = null;
                businessEvent.LastError = TruncateError(ex.Message);

                if (businessEvent.AttemptCount >= options.MaxAttempts)
                {
                    businessEvent.Status = "Failed";
                    businessEvent.NextAttemptAtUtc = null;
                }
                else
                {
                    businessEvent.Status = "Pending";
                    businessEvent.NextAttemptAtUtc = failureUtc.AddSeconds(
                        Math.Max(5, options.PollIntervalSeconds) * Math.Max(1, businessEvent.AttemptCount));
                }

                await dbContext.SaveChangesAsync(cancellationToken);
            }
        }

        return completedCount;
    }

    private async Task<List<string>> ClaimPendingEventIdsAsync(
        int batchSize,
        int maxAttempts,
        DateTime nowUtc,
        DateTime leaseExpiresAtUtc,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var candidates = await dbContext.BusinessEvents
            .FromSqlInterpolated($"""
                SELECT * FROM "BusinessEvents"
                WHERE (("Status" = 'Pending') OR ("Status" = 'Processing' AND "LeaseExpiresAtUtc" <= {nowUtc}))
                  AND ("NextAttemptAtUtc" IS NULL OR "NextAttemptAtUtc" <= {nowUtc})
                  AND "AttemptCount" < {maxAttempts}
                ORDER BY "OccurredAtUtc", "EventId"
                FOR UPDATE SKIP LOCKED
                LIMIT {batchSize}
                """)
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return [];
        }

        var claimedIds = new List<string>(candidates.Count);
        foreach (var ev in candidates)
        {
            ev.Status = "Processing";
            ev.ClaimedAtUtc = nowUtc;
            ev.LeaseExpiresAtUtc = leaseExpiresAtUtc;
            ev.AttemptCount += 1;
            claimedIds.Add(ev.EventId);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return claimedIds;
    }

    private static string TruncateError(string? message)
    {
        var trimmed = string.IsNullOrWhiteSpace(message) ? "Business event dispatch failed." : message.Trim();
        return trimmed.Length <= 500 ? trimmed : string.Concat(trimmed[..497], "...");
    }
}
