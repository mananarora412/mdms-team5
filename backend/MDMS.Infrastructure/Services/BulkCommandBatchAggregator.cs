using MDMS.Application.DTOs;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Concurrency-safe aggregator that recalculates a BulkCommandRequest's status and CompletedAtUtc
/// from its persisted MeterCommands under a PostgreSQL row lock (FOR UPDATE).
/// </summary>
internal static class BulkCommandBatchAggregator
{
    public static async Task<string?> RecalculateBatchStatusAsync(
        MdmsDbContext dbContext,
        long requestId,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        // Serialize concurrent batch-status updates on the parent BulkCommandRequest row.
        await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            SELECT 1 FROM "BulkCommandRequests"
            WHERE "RequestId" = {requestId}
            FOR UPDATE
            """,
            cancellationToken);

        var counts = await dbContext.MeterCommands
            .Where(c => c.RequestId == requestId)
            .GroupBy(c => c.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var pending = 0;
        var queued = 0;
        var processing = 0;
        var succeeded = 0;
        var failed = 0;

        foreach (var item in counts)
        {
            switch (item.Status)
            {
                case nameof(MeterCommandStatus.Pending):
                    pending = item.Count;
                    break;
                case nameof(MeterCommandStatus.Queued):
                    queued = item.Count;
                    break;
                case nameof(MeterCommandStatus.Processing):
                    processing = item.Count;
                    break;
                case nameof(MeterCommandStatus.Succeeded):
                    succeeded = item.Count;
                    break;
                case nameof(MeterCommandStatus.Failed):
                    failed = item.Count;
                    break;
            }
        }

        var total = pending + queued + processing + succeeded + failed;
        if (total == 0)
        {
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }

            return null;
        }

        string nextStatus;
        DateTime? completedAt = null;

        if (pending == total)
        {
            nextStatus = nameof(BulkCommandRequestStatus.Pending);
        }
        else if (succeeded == total)
        {
            nextStatus = nameof(BulkCommandRequestStatus.Completed);
            completedAt = utcNow;
        }
        else if (failed == total)
        {
            nextStatus = nameof(BulkCommandRequestStatus.Failed);
            completedAt = utcNow;
        }
        else if (pending == 0 && queued == 0 && processing == 0 && succeeded > 0 && failed > 0)
        {
            nextStatus = nameof(BulkCommandRequestStatus.CompletedWithErrors);
            completedAt = utcNow;
        }
        else
        {
            nextStatus = nameof(BulkCommandRequestStatus.InProgress);
        }

        if (completedAt.HasValue)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE "BulkCommandRequests"
                SET "Status" = {nextStatus},
                    "CompletedAtUtc" = COALESCE("CompletedAtUtc", {completedAt.Value})
                WHERE "RequestId" = {requestId}
                """,
                cancellationToken);
        }
        else
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""
                UPDATE "BulkCommandRequests"
                SET "Status" = {nextStatus},
                    "CompletedAtUtc" = NULL
                WHERE "RequestId" = {requestId}
                """,
                cancellationToken);
        }

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return nextStatus;
    }
}
