using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

public sealed class CommandRecoveryService(
    MdmsDbContext dbContext,
    IBulkCommandPublisher bulkCommandPublisher,
    IAuditWriter auditWriter,
    TimeProvider timeProvider,
    IOptions<WorkerOptions> workerOptions,
    ILogger<CommandRecoveryService> logger,
    IRealtimeNotifier? realtimeNotifier = null) : ICommandRecoveryService
{
    private readonly WorkerOptions _options = workerOptions.Value;

    public async Task<int> RecoverPendingAndStaleCommandsAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow().UtcDateTime;
        var batchSize = _options.RecoveryBatchSize;
        var recoveredCount = 0;

        recoveredCount += await FailExhaustedCommandsAsync(now, batchSize, cancellationToken);
        recoveredCount += await ResetStaleProcessingClaimsAsync(now, batchSize, cancellationToken);
        recoveredCount += await RepublishEligibleCommandsAsync(now, batchSize, cancellationToken);

        return recoveredCount;
    }

    private async Task<int> FailExhaustedCommandsAsync(
        DateTime now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var exhausted = await dbContext.MeterCommands
            .AsNoTracking()
            .Where(c =>
                c.AttemptCount >= _options.MaxCommandAttempts &&
                ((c.Status == nameof(MeterCommandStatus.Processing) && (c.LeaseExpiresAtUtc == null || c.LeaseExpiresAtUtc <= now)) ||
                 (c.Status == nameof(MeterCommandStatus.Pending) && c.Request.CreatedAtUtc <= now.AddSeconds(-_options.PendingPublishGraceSeconds)) ||
                 (c.Status == nameof(MeterCommandStatus.Queued) && c.QueuedAtUtc != null && c.QueuedAtUtc <= now.AddSeconds(-_options.StaleQueuedThresholdSeconds))))
            .OrderBy(c => c.CommandId)
            .Take(batchSize)
            .Select(c => new
            {
                c.CommandId,
                c.RequestId,
                c.CommandType,
                c.AttemptCount,
                MeterNumber = c.Meter.MeterNumber,
                ZoneId = c.Meter.ZoneId
            })
            .ToListAsync(cancellationToken);

        if (exhausted.Count == 0)
        {
            return 0;
        }

        var affectedCount = 0;
        var touchedRequests = new Dictionary<long, HashSet<int>>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        foreach (var item in exhausted)
        {
            var errorMessage = $"Command failed after exhausting maximum attempts ({_options.MaxCommandAttempts}).";
            var updated = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE "MeterCommands"
                SET "Status" = 'Failed',
                    "ErrorMessage" = {errorMessage},
                    "CompletedAtUtc" = {now},
                    "LeaseExpiresAtUtc" = NULL
                WHERE "CommandId" = {item.CommandId}
                  AND "Status" NOT IN ('Succeeded', 'Failed')
                  AND "AttemptCount" >= {_options.MaxCommandAttempts}
                  AND (
                      "Status" <> 'Processing'
                      OR "LeaseExpiresAtUtc" IS NULL
                      OR "LeaseExpiresAtUtc" <= {now}
                  )
                """,
                cancellationToken);

            if (updated > 0)
            {
                affectedCount++;
                if (!touchedRequests.TryGetValue(item.RequestId, out var zones))
                {
                    zones = [];
                    touchedRequests[item.RequestId] = zones;
                }
                zones.Add(item.ZoneId);

                auditWriter.Add(new AuditEntry(
                    ActorUserId: null,
                    Action: "MeterCommand.RecoveryFailed",
                    Resource: $"MeterCommand:{item.CommandId}",
                    Status: "Failed",
                    Details: $"RequestId={item.RequestId}, Meter={item.MeterNumber}, Type={item.CommandType}, Attempt={item.AttemptCount}. {errorMessage}",
                    TimestampUtc: now));
            }
        }

        foreach (var requestId in touchedRequests.Keys)
        {
            await BulkCommandBatchAggregator.RecalculateBatchStatusAsync(dbContext, requestId, now, cancellationToken);
        }

        if (affectedCount > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        if (realtimeNotifier is not null && affectedCount > 0)
        {
            foreach (var (requestId, zones) in touchedRequests)
            {
                var (scopeType, scopeId) = zones.Count == 1
                    ? (RealtimeConstants.Scopes.Zone, (int?)zones.First())
                    : (RealtimeConstants.Scopes.Enterprise, (int?)null);

                try
                {
                    await realtimeNotifier.PublishInvalidationAsync(
                        new RealtimeInvalidationEvent(
                            EventType: RealtimeConstants.EventTypes.CommandStatusChanged,
                            ScopeType: scopeType,
                            ScopeId: scopeId,
                            EntityId: requestId,
                            OccurredAtUtc: now,
                            CorrelationId: Guid.NewGuid()),
                        cancellationToken);
                }
                catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(
                        ex,
                        "Post-commit realtime invalidation failed during command recovery for BulkCommandRequest {RequestId}.",
                        requestId);
                }
            }
        }

        return affectedCount;
    }

    private async Task<int> ResetStaleProcessingClaimsAsync(
        DateTime now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var staleProcessing = await dbContext.MeterCommands
            .AsNoTracking()
            .Where(c =>
                c.Status == nameof(MeterCommandStatus.Processing) &&
                c.AttemptCount < _options.MaxCommandAttempts &&
                (c.LeaseExpiresAtUtc == null || c.LeaseExpiresAtUtc <= now))
            .OrderBy(c => c.CommandId)
            .Take(batchSize)
            .Select(c => new { c.CommandId, c.RequestId })
            .ToListAsync(cancellationToken);

        if (staleProcessing.Count == 0)
        {
            return 0;
        }

        var resetCount = 0;
        var touchedRequests = new HashSet<long>();

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        foreach (var item in staleProcessing)
        {
            var updated = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE "MeterCommands"
                SET "Status" = 'Pending',
                    "LeaseExpiresAtUtc" = NULL,
                    "ErrorMessage" = 'Recovered after stale processing lease expiration.'
                WHERE "CommandId" = {item.CommandId}
                  AND "Status" = 'Processing'
                  AND "AttemptCount" < {_options.MaxCommandAttempts}
                  AND ("LeaseExpiresAtUtc" IS NULL OR "LeaseExpiresAtUtc" <= {now})
                """,
                cancellationToken);

            if (updated > 0)
            {
                resetCount++;
                touchedRequests.Add(item.RequestId);
                logger.LogWarning(
                    "Recovered stale Processing command back to Pending (CommandId={CommandId}, RequestId={RequestId}).",
                    item.CommandId,
                    item.RequestId);
            }
        }

        foreach (var requestId in touchedRequests)
        {
            await BulkCommandBatchAggregator.RecalculateBatchStatusAsync(dbContext, requestId, now, cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return resetCount;
    }

    private async Task<int> RepublishEligibleCommandsAsync(
        DateTime now,
        int batchSize,
        CancellationToken cancellationToken)
    {
        var pendingCutoff = now.AddSeconds(-_options.PendingPublishGraceSeconds);
        var queuedCutoff = now.AddSeconds(-_options.StaleQueuedThresholdSeconds);
        var pendingRecoveryLeaseExpiresAt = now.AddSeconds(Math.Max(1, _options.PendingPublishRecoveryIntervalSeconds - 1));

        var candidates = await dbContext.MeterCommands
            .AsNoTracking()
            .Where(c =>
                c.AttemptCount < _options.MaxCommandAttempts &&
                ((c.Status == nameof(MeterCommandStatus.Pending) &&
                  c.Request.CreatedAtUtc <= pendingCutoff &&
                  (c.LeaseExpiresAtUtc == null || c.LeaseExpiresAtUtc <= now)) ||
                 (c.Status == nameof(MeterCommandStatus.Queued) &&
                  (c.QueuedAtUtc == null || c.QueuedAtUtc <= queuedCutoff))))
            .OrderBy(c => c.CommandId)
            .Take(batchSize)
            .Select(c => new
            {
                c.CommandId,
                c.RequestId,
                c.Request.CorrelationId,
                c.MeterId,
                c.CommandType,
                c.Status,
                c.AttemptCount,
                c.QueuedAtUtc
            })
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return 0;
        }

        var recoveredCount = 0;
        var touchedRequests = new HashSet<long>();

        foreach (var item in candidates)
        {
            var isStaleQueued = string.Equals(item.Status, nameof(MeterCommandStatus.Queued), StringComparison.Ordinal);

            // Atomically claim the recovery slot in PostgreSQL so concurrent Worker instances
            // cannot simultaneously republish or double-increment AttemptCount for the same command.
            int claimedRows;
            if (isStaleQueued)
            {
                claimedRows = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE "MeterCommands"
                    SET "QueuedAtUtc" = {now},
                        "AttemptCount" = "AttemptCount" + 1
                    WHERE "CommandId" = {item.CommandId}
                      AND "Status" = 'Queued'
                      AND "AttemptCount" < {_options.MaxCommandAttempts}
                      AND ("QueuedAtUtc" IS NULL OR "QueuedAtUtc" <= {queuedCutoff})
                    """,
                    cancellationToken);
            }
            else
            {
                claimedRows = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE "MeterCommands"
                    SET "LeaseExpiresAtUtc" = {pendingRecoveryLeaseExpiresAt}
                    WHERE "CommandId" = {item.CommandId}
                      AND "Status" = 'Pending'
                      AND "AttemptCount" < {_options.MaxCommandAttempts}
                      AND ("LeaseExpiresAtUtc" IS NULL OR "LeaseExpiresAtUtc" <= {now})
                    """,
                    cancellationToken);
            }

            if (claimedRows == 0)
            {
                continue;
            }

            var messageId = $"cmd-{item.CommandId}-rec-{Guid.NewGuid():N}";
            var message = new MeterCommandMessage(
                MessageId: messageId,
                SchemaVersion: MeterCommandMessage.CurrentSchemaVersion,
                CorrelationId: item.CorrelationId,
                CommandId: item.CommandId,
                BatchRequestId: item.RequestId,
                MeterId: item.MeterId,
                CommandType: item.CommandType,
                OccurredAtUtc: now);

            var published = false;
            try
            {
                published = await bulkCommandPublisher.PublishAsync(message, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogError(
                    ex,
                    "Recovery publish threw exception for CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, MessageId={MessageId}, CorrelationId={CorrelationId}.",
                    item.CommandId,
                    item.RequestId,
                    item.MeterId,
                    messageId,
                    item.CorrelationId);
            }

            if (published)
            {
                var queuedAt = timeProvider.GetUtcNow().UtcDateTime;
                var updated = await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE "MeterCommands"
                    SET "Status" = 'Queued',
                        "QueuedAtUtc" = {queuedAt},
                        "MessageId" = {messageId},
                        "LeaseExpiresAtUtc" = NULL,
                        "ErrorMessage" = NULL
                    WHERE "CommandId" = {item.CommandId}
                      AND "Status" IN ('Pending', 'Queued')
                    """,
                    cancellationToken);

                if (updated > 0)
                {
                    recoveredCount++;
                    touchedRequests.Add(item.RequestId);
                    logger.LogInformation(
                        "Recovery republished MeterCommand (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, PreviousStatus={PreviousStatus}, MessageId={MessageId}, CorrelationId={CorrelationId}).",
                        item.CommandId,
                        item.RequestId,
                        item.MeterId,
                        item.Status,
                        messageId,
                        item.CorrelationId);
                }
            }
            else if (!isStaleQueued)
            {
                // Bounded retry accounting for Pending commands when RabbitMQ is unavailable.
                await dbContext.Database.ExecuteSqlInterpolatedAsync(
                    $"""
                    UPDATE "MeterCommands"
                    SET "AttemptCount" = "AttemptCount" + 1,
                        "ErrorMessage" = 'Broker publish failed during recovery.'
                    WHERE "CommandId" = {item.CommandId}
                      AND "Status" = 'Pending'
                      AND "AttemptCount" < {_options.MaxCommandAttempts}
                    """,
                    cancellationToken);

                touchedRequests.Add(item.RequestId);
            }
        }

        if (touchedRequests.Count > 0)
        {
            var aggNow = timeProvider.GetUtcNow().UtcDateTime;
            foreach (var requestId in touchedRequests)
            {
                await BulkCommandBatchAggregator.RecalculateBatchStatusAsync(dbContext, requestId, aggNow, cancellationToken);
            }
        }

        return recoveredCount;
    }
}
