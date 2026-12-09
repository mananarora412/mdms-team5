using System.Text.Json;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

public sealed class MeterCommandMessageHandler(
    MdmsDbContext dbContext,
    IMeterPingSimulator pingSimulator,
    IAuditWriter auditWriter,
    TimeProvider timeProvider,
    IOptions<WorkerOptions> workerOptions,
    ILogger<MeterCommandMessageHandler> logger,
    IRealtimeNotifier? realtimeNotifier = null) : IMeterCommandMessageHandler
{
    private readonly WorkerOptions _workerOptions = workerOptions.Value;

    public async Task<CommandProcessingOutcome> HandleAsync(
        MeterCommandMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        var commandInfo = await dbContext.MeterCommands
            .AsNoTracking()
            .Where(c => c.CommandId == message.CommandId)
            .Select(c => new
            {
                c.CommandId,
                c.RequestId,
                c.MeterId,
                c.CommandType,
                c.Status,
                c.AttemptCount,
                c.LeaseExpiresAtUtc,
                MeterNumber = c.Meter.MeterNumber,
                MeterStatus = c.Meter.Status,
                ZoneId = c.Meter.ZoneId
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (commandInfo is null)
        {
            logger.LogWarning(
                "Rejecting message for missing MeterCommand (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, MessageId={MessageId}, CorrelationId={CorrelationId}).",
                message.CommandId,
                message.BatchRequestId,
                message.MeterId,
                message.MessageId,
                message.CorrelationId);
            return CommandProcessingOutcome.Terminal("Command record not found.");
        }

        if (commandInfo.RequestId != message.BatchRequestId ||
            commandInfo.MeterId != message.MeterId ||
            !string.Equals(commandInfo.CommandType, message.CommandType, StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Rejecting inconsistent MeterCommandMessage (CommandId={CommandId}, ExpectedRequestId={ExpectedRequestId}, ActualRequestId={ActualRequestId}, ExpectedMeterId={ExpectedMeterId}, ActualMeterId={ActualMeterId}, ExpectedType={ExpectedType}, ActualType={ActualType}, MessageId={MessageId}).",
                message.CommandId,
                commandInfo.RequestId,
                message.BatchRequestId,
                commandInfo.MeterId,
                message.MeterId,
                commandInfo.CommandType,
                message.CommandType,
                message.MessageId);
            return CommandProcessingOutcome.Terminal("Message metadata does not match persisted MeterCommand.");
        }

        if (IsTerminalStatus(commandInfo.Status))
        {
            logger.LogInformation(
                "Ignoring duplicate delivery for already-terminal MeterCommand (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, Status={Status}, MessageId={MessageId}, CorrelationId={CorrelationId}).",
                commandInfo.CommandId,
                commandInfo.RequestId,
                commandInfo.MeterId,
                commandInfo.Status,
                message.MessageId,
                message.CorrelationId);
            return CommandProcessingOutcome.Succeeded();
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var leaseExpiresAt = now.AddSeconds(_workerOptions.StaleClaimTimeoutSeconds);

        var claimed = await TryAtomicClaimAsync(
            commandInfo.CommandId,
            commandInfo.RequestId,
            commandInfo.MeterId,
            commandInfo.CommandType,
            message.MessageId,
            now,
            leaseExpiresAt,
            cancellationToken);

        if (claimed is null)
        {
            var current = await dbContext.MeterCommands
                .AsNoTracking()
                .Where(c => c.CommandId == commandInfo.CommandId)
                .Select(c => new { c.Status, c.AttemptCount, c.LeaseExpiresAtUtc })
                .FirstOrDefaultAsync(cancellationToken);

            if (current is null)
            {
                return CommandProcessingOutcome.Terminal("Command record no longer exists.");
            }

            if (IsTerminalStatus(current.Status))
            {
                return CommandProcessingOutcome.Succeeded();
            }

            if (string.Equals(current.Status, nameof(MeterCommandStatus.Processing), StringComparison.Ordinal) &&
                current.LeaseExpiresAtUtc.HasValue &&
                current.LeaseExpiresAtUtc.Value > now)
            {
                logger.LogInformation(
                    "Skipping concurrent duplicate delivery while active claim is held (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, LeaseExpiresAtUtc={LeaseExpiresAtUtc}, MessageId={MessageId}).",
                    commandInfo.CommandId,
                    commandInfo.RequestId,
                    commandInfo.MeterId,
                    current.LeaseExpiresAtUtc.Value,
                    message.MessageId);
                return CommandProcessingOutcome.Retryable("Command is currently claimed by another worker.");
            }

            if (current.AttemptCount >= _workerOptions.MaxCommandAttempts)
            {
                await MarkRetryExhaustedAsync(
                    commandInfo.CommandId,
                    commandInfo.RequestId,
                    commandInfo.ZoneId,
                    commandInfo.MeterNumber,
                    commandInfo.CommandType,
                    current.AttemptCount,
                    now,
                    cancellationToken);
                return CommandProcessingOutcome.Terminal("Command exceeded maximum execution attempts.");
            }

            return CommandProcessingOutcome.Retryable("Command could not be claimed; retrying.");
        }

        logger.LogInformation(
            "Claimed MeterCommand for execution (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, CommandType={CommandType}, Attempt={Attempt}, MessageId={MessageId}, CorrelationId={CorrelationId}).",
            commandInfo.CommandId,
            commandInfo.RequestId,
            commandInfo.MeterId,
            commandInfo.CommandType,
            claimed.AttemptCount,
            message.MessageId,
            message.CorrelationId);

        using var executionCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        executionCts.CancelAfter(TimeSpan.FromSeconds(_workerOptions.CommandExecutionTimeoutSeconds));

        CommandExecutionResult execResult;
        try
        {
            execResult = commandInfo.CommandType switch
            {
                nameof(MeterCommandType.PingMeter) => await ExecutePingMeterAsync(
                    commandInfo.MeterId,
                    commandInfo.MeterNumber,
                    commandInfo.MeterStatus,
                    claimed.AttemptCount,
                    executionCts.Token),
                nameof(MeterCommandType.RequestLatestReading) => await ExecuteRequestLatestReadingAsync(
                    commandInfo.MeterId,
                    commandInfo.MeterNumber,
                    executionCts.Token),
                _ => CommandExecutionResult.PermanentFailure(
                    "Unsupported command type",
                    $"Unsupported command type '{commandInfo.CommandType}'.",
                    JsonSerializer.Serialize(new { commandType = commandInfo.CommandType, error = "Unsupported command type" }))
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            execResult = CommandExecutionResult.TransientFailure(
                $"Execution timed out after {_workerOptions.CommandExecutionTimeoutSeconds}s.");
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Transient error during command execution (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, Attempt={Attempt}).",
                commandInfo.CommandId,
                commandInfo.RequestId,
                commandInfo.MeterId,
                claimed.AttemptCount);
            execResult = CommandExecutionResult.TransientFailure($"Execution error: {ex.Message}");
        }

        var completedAt = timeProvider.GetUtcNow().UtcDateTime;

        if (execResult.IsTransient && claimed.AttemptCount < _workerOptions.MaxCommandAttempts)
        {
            return await PersistTransientFailureAsync(
                commandInfo.CommandId,
                commandInfo.RequestId,
                claimed.AttemptCount,
                claimed.ClaimedAtUtc,
                execResult.ErrorMessage ?? "Transient execution failure.",
                completedAt,
                cancellationToken);
        }

        var finalSuccess = execResult.IsSuccess;
        var finalError = execResult.IsSuccess
            ? null
            : execResult.ErrorMessage ?? "Command execution failed.";
        var finalSummary = execResult.ResultSummary ?? (finalSuccess ? "Succeeded" : finalError);
        var finalPayloadJson = execResult.ResultPayloadJson ?? JsonSerializer.Serialize(new
        {
            meterId = commandInfo.MeterId,
            meterNumber = commandInfo.MeterNumber,
            commandType = commandInfo.CommandType,
            succeeded = finalSuccess,
            failureReason = finalError,
            executedAtUtc = completedAt
        });

        return await PersistTerminalResultAsync(
            commandInfo.CommandId,
            commandInfo.RequestId,
            commandInfo.MeterId,
            commandInfo.ZoneId,
            commandInfo.MeterNumber,
            commandInfo.CommandType,
            claimed.AttemptCount,
            claimed.ClaimedAtUtc,
            finalSuccess,
            finalSummary,
            finalPayloadJson,
            finalError,
            message.MessageId,
            message.CorrelationId,
            completedAt,
            cancellationToken);
    }

    private async Task<ClaimedCommandInfo?> TryAtomicClaimAsync(
        long commandId,
        long requestId,
        int meterId,
        string commandType,
        string messageId,
        DateTime now,
        DateTime leaseExpiresAt,
        CancellationToken cancellationToken)
    {
        var claimed = await dbContext.Database
            .SqlQueryRaw<ClaimedCommandInfo>(
                """
                UPDATE "MeterCommands"
                SET "Status" = 'Processing',
                    "AttemptCount" = "AttemptCount" + 1,
                    "ClaimedAtUtc" = {0},
                    "LeaseExpiresAtUtc" = {1},
                    "MessageId" = {2},
                    "ErrorMessage" = NULL
                WHERE "CommandId" = {3}
                  AND "RequestId" = {4}
                  AND "MeterId" = {5}
                  AND "CommandType" = {6}
                  AND "AttemptCount" < {7}
                  AND (
                      "Status" IN ('Pending', 'Queued')
                      OR ("Status" = 'Processing' AND ("LeaseExpiresAtUtc" IS NULL OR "LeaseExpiresAtUtc" <= {0}))
                  )
                RETURNING "AttemptCount", "ClaimedAtUtc"
                """,
                now,
                leaseExpiresAt,
                messageId,
                commandId,
                requestId,
                meterId,
                commandType,
                _workerOptions.MaxCommandAttempts)
            .ToListAsync(cancellationToken);

        return claimed.FirstOrDefault();
    }

    private async Task<CommandExecutionResult> ExecutePingMeterAsync(
        int meterId,
        string meterNumber,
        string meterStatus,
        int attemptNumber,
        CancellationToken cancellationToken)
    {
        var executedAt = timeProvider.GetUtcNow().UtcDateTime;
        var ping = await pingSimulator.PingAsync(meterId, meterNumber, meterStatus, attemptNumber, cancellationToken);

        if (ping.Reachable)
        {
            var payload = JsonSerializer.Serialize(new
            {
                meterId,
                meterNumber,
                commandType = nameof(MeterCommandType.PingMeter),
                reachable = true,
                latencyMs = ping.LatencyMs,
                gatewayStatus = "Online",
                executedAtUtc = executedAt,
                failureReason = (string?)null
            });

            return CommandExecutionResult.Succeeded($"Reachable ({ping.LatencyMs} ms)", payload);
        }

        if (ping.IsTransientFailure)
        {
            return CommandExecutionResult.TransientFailure(ping.FailureReason ?? "Simulated transient ping failure.");
        }

        var failureReason = ping.FailureReason ?? "Meter gateway did not respond.";
        var failedPayload = JsonSerializer.Serialize(new
        {
            meterId,
            meterNumber,
            commandType = nameof(MeterCommandType.PingMeter),
            reachable = false,
            latencyMs = (int?)null,
            gatewayStatus = "Unreachable",
            executedAtUtc = executedAt,
            failureReason
        });

        return CommandExecutionResult.PermanentFailure(
            $"Unreachable: {failureReason}",
            failureReason,
            failedPayload);
    }

    private async Task<CommandExecutionResult> ExecuteRequestLatestReadingAsync(
        int meterId,
        string meterNumber,
        CancellationToken cancellationToken)
    {
        var executedAt = timeProvider.GetUtcNow().UtcDateTime;

        var latestReading = await dbContext.MeterReadings
            .AsNoTracking()
            .Where(r => r.MeterId == meterId)
            .OrderByDescending(r => r.ReadingTime)
            .ThenByDescending(r => r.ReadingId)
            .Select(r => new
            {
                r.ReadingId,
                r.ReadingTime,
                r.ReadingValue,
                r.Consumption,
                r.Source
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (latestReading is null)
        {
            var noReadingPayload = JsonSerializer.Serialize(new
            {
                meterId,
                meterNumber,
                commandType = nameof(MeterCommandType.RequestLatestReading),
                hasReading = false,
                executedAtUtc = executedAt,
                failureReason = "No readings available for this meter."
            });

            return CommandExecutionResult.PermanentFailure(
                "No readings available",
                "No readings available for this meter.",
                noReadingPayload);
        }

        var readingTimeUtc = DateTime.SpecifyKind(latestReading.ReadingTime, DateTimeKind.Utc);
        var payload = JsonSerializer.Serialize(new
        {
            meterId,
            meterNumber,
            commandType = nameof(MeterCommandType.RequestLatestReading),
            hasReading = true,
            readingId = latestReading.ReadingId,
            readingTimeUtc,
            readingValue = latestReading.ReadingValue,
            consumption = latestReading.Consumption,
            source = latestReading.Source,
            executedAtUtc = executedAt
        });

        return CommandExecutionResult.Succeeded(
            $"Latest: {latestReading.ReadingValue:0.######} kWh at {readingTimeUtc:yyyy-MM-ddTHH:mm:ssZ}",
            payload);
    }

    private async Task<CommandProcessingOutcome> PersistTransientFailureAsync(
        long commandId,
        long requestId,
        int claimedAttemptCount,
        DateTime claimedAtUtc,
        string errorMessage,
        DateTime now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var updated = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "MeterCommands"
            SET "Status" = 'Queued',
                "LeaseExpiresAtUtc" = NULL,
                "ErrorMessage" = {Truncate(errorMessage, 500)}
            WHERE "CommandId" = {commandId}
              AND "Status" = 'Processing'
              AND "AttemptCount" = {claimedAttemptCount}
              AND "ClaimedAtUtc" = {claimedAtUtc}
            """,
            cancellationToken);

        if (updated == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return CommandProcessingOutcome.Succeeded();
        }

        await BulkCommandBatchAggregator.RecalculateBatchStatusAsync(dbContext, requestId, now, cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return CommandProcessingOutcome.Retryable(errorMessage);
    }

    private async Task<CommandProcessingOutcome> PersistTerminalResultAsync(
        long commandId,
        long requestId,
        int meterId,
        int zoneId,
        string meterNumber,
        string commandType,
        int claimedAttemptCount,
        DateTime claimedAtUtc,
        bool isSuccess,
        string? resultSummary,
        string resultPayloadJson,
        string? errorMessage,
        string messageId,
        Guid correlationId,
        DateTime completedAt,
        CancellationToken cancellationToken)
    {
        var nextStatus = isSuccess
            ? nameof(MeterCommandStatus.Succeeded)
            : nameof(MeterCommandStatus.Failed);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var updated = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "MeterCommands"
            SET "Status" = {nextStatus},
                "ResultSummary" = {Truncate(resultSummary, 500)},
                "ResultPayloadJson" = CAST({resultPayloadJson} AS jsonb),
                "ErrorMessage" = {Truncate(errorMessage, 500)},
                "CompletedAtUtc" = {completedAt},
                "LeaseExpiresAtUtc" = NULL
            WHERE "CommandId" = {commandId}
              AND "Status" = 'Processing'
              AND "AttemptCount" = {claimedAttemptCount}
              AND "ClaimedAtUtc" = {claimedAtUtc}
            """,
            cancellationToken);

        if (updated == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            logger.LogWarning(
                "Aborted terminal result persistence because claim was superseded or already completed (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, Attempt={Attempt}, MessageId={MessageId}).",
                commandId,
                requestId,
                meterId,
                claimedAttemptCount,
                messageId);
            return CommandProcessingOutcome.Succeeded();
        }

        var batchStatus = await BulkCommandBatchAggregator.RecalculateBatchStatusAsync(
            dbContext,
            requestId,
            completedAt,
            cancellationToken);

        auditWriter.Add(new AuditEntry(
            ActorUserId: null,
            Action: isSuccess ? "MeterCommand.Succeeded" : "MeterCommand.Failed",
            Resource: $"MeterCommand:{commandId}",
            Status: isSuccess ? "Success" : "Failed",
            Details: $"RequestId={requestId}, Meter={meterNumber}, Type={commandType}, Attempt={claimedAttemptCount}, BatchStatus={batchStatus}. {resultSummary}",
            TimestampUtc: completedAt));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        await PublishCommandInvalidationBestEffortAsync(
            requestId,
            zoneId,
            completedAt,
            correlationId,
            cancellationToken);

        logger.LogInformation(
            "Persisted terminal MeterCommand outcome (CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, Status={Status}, BatchStatus={BatchStatus}, Attempt={Attempt}, MessageId={MessageId}, CorrelationId={CorrelationId}).",
            commandId,
            requestId,
            meterId,
            nextStatus,
            batchStatus,
            claimedAttemptCount,
            messageId,
            correlationId);

        return isSuccess
            ? CommandProcessingOutcome.Succeeded()
            : CommandProcessingOutcome.Terminal(errorMessage ?? "Command failed.");
    }

    private async Task MarkRetryExhaustedAsync(
        long commandId,
        long requestId,
        int zoneId,
        string meterNumber,
        string commandType,
        int attemptCount,
        DateTime now,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var errorMessage = $"Command exceeded maximum execution attempts ({_workerOptions.MaxCommandAttempts}).";
        var updated = await dbContext.Database.ExecuteSqlInterpolatedAsync(
            $"""
            UPDATE "MeterCommands"
            SET "Status" = 'Failed',
                "ErrorMessage" = {errorMessage},
                "CompletedAtUtc" = {now},
                "LeaseExpiresAtUtc" = NULL
            WHERE "CommandId" = {commandId}
              AND "Status" NOT IN ('Succeeded', 'Failed')
              AND "AttemptCount" >= {_workerOptions.MaxCommandAttempts}
            """,
            cancellationToken);

        if (updated > 0)
        {
            await BulkCommandBatchAggregator.RecalculateBatchStatusAsync(dbContext, requestId, now, cancellationToken);
            auditWriter.Add(new AuditEntry(
                ActorUserId: null,
                Action: "MeterCommand.Failed",
                Resource: $"MeterCommand:{commandId}",
                Status: "Failed",
                Details: $"RequestId={requestId}, Meter={meterNumber}, Type={commandType}, Attempt={attemptCount}. {errorMessage}",
                TimestampUtc: now));
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);

        if (updated > 0)
        {
            await PublishCommandInvalidationBestEffortAsync(
                requestId,
                zoneId,
                now,
                Guid.NewGuid(),
                cancellationToken);
        }
    }

    private async Task PublishCommandInvalidationBestEffortAsync(
        long requestId,
        int zoneId,
        DateTime occurredAtUtc,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        if (realtimeNotifier is null)
        {
            return;
        }

        try
        {
            await realtimeNotifier.PublishInvalidationAsync(
                new RealtimeInvalidationEvent(
                    EventType: RealtimeConstants.EventTypes.CommandStatusChanged,
                    ScopeType: RealtimeConstants.Scopes.Zone,
                    ScopeId: zoneId,
                    EntityId: requestId,
                    OccurredAtUtc: occurredAtUtc,
                    CorrelationId: correlationId),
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
                "Post-commit realtime invalidation failed for BulkCommandRequest {RequestId} (ZoneId={ZoneId}).",
                requestId,
                zoneId);
        }
    }

    private static bool IsTerminalStatus(string status) =>
        string.Equals(status, nameof(MeterCommandStatus.Succeeded), StringComparison.Ordinal) ||
        string.Equals(status, nameof(MeterCommandStatus.Failed), StringComparison.Ordinal);

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }

    private sealed record ClaimedCommandInfo(int AttemptCount, DateTime ClaimedAtUtc);

    private sealed record CommandExecutionResult(
        bool IsSuccess,
        bool IsTransient,
        string? ResultSummary,
        string? ResultPayloadJson,
        string? ErrorMessage)
    {
        public static CommandExecutionResult Succeeded(string summary, string payloadJson) =>
            new(true, false, summary, payloadJson, null);

        public static CommandExecutionResult TransientFailure(string errorMessage) =>
            new(false, true, null, null, errorMessage);

        public static CommandExecutionResult PermanentFailure(string summary, string errorMessage, string payloadJson) =>
            new(false, false, summary, payloadJson, errorMessage);
    }
}
