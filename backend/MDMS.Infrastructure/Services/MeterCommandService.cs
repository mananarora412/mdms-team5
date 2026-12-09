using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Infrastructure.Services;

public sealed class MeterCommandService(
    MdmsDbContext dbContext,
    ICurrentUserService currentUserService,
    IBulkCommandPublisher bulkCommandPublisher,
    IAuditWriter auditWriter,
    TimeProvider timeProvider,
    IOptions<BulkCommandOptions> bulkCommandOptions,
    ILogger<MeterCommandService> logger,
    IRealtimeNotifier? realtimeNotifier = null,
    IRolePermissionEvaluator? rolePermissionEvaluator = null) : IMeterCommandService
{
    private readonly BulkCommandOptions _options = bulkCommandOptions.Value;

    public async Task<MutationResult<BulkCommandSubmissionResponse>> SubmitBulkAsync(
        SubmitBulkCommandRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var actor = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!actor.IsEnterpriseAdmin && !actor.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }

        if (actor.IsZoneAdmin && !actor.ZoneId.HasValue)
        {
            throw new ForbiddenAccessException(
                "Zone administrator does not have an assigned zone.",
                "zone_assignment_missing");
        }

        if (rolePermissionEvaluator is not null)
        {
            await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.CommandsBulkSubmit, cancellationToken);
        }

        if (!TryParseCommandType(request.CommandType, out var parsedCommandType))
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "commandType",
                "CommandType must be 'PingMeter' or 'RequestLatestReading'.",
                "invalid_command_type");
        }

        var normalizedCommandType = parsedCommandType.ToString();

        if (request.MeterIds is null || request.MeterIds.Count == 0)
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "meterIds",
                "At least one meterId must be selected.",
                "empty_meter_selection");
        }

        if (request.MeterIds.Count > _options.MaxBatchSize)
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "meterIds",
                $"A bulk command batch cannot exceed {_options.MaxBatchSize} meters.",
                "batch_size_exceeded");
        }

        if (request.MeterIds.Any(id => id <= 0))
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "meterIds",
                "All meterIds must be positive integers.",
                "invalid_meter_ids");
        }

        var distinctMeterIds = request.MeterIds.Distinct().ToList();
        if (distinctMeterIds.Count != request.MeterIds.Count)
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "meterIds",
                "Duplicate meterIds are not allowed in a bulk command request.",
                "duplicate_meter_ids");
        }

        var normalizedIdempotencyKey = string.IsNullOrWhiteSpace(request.IdempotencyKey)
            ? null
            : request.IdempotencyKey.Trim();

        if (normalizedIdempotencyKey is { Length: > 100 })
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "idempotencyKey",
                "IdempotencyKey cannot exceed 100 characters.",
                "invalid_idempotency_key");
        }

        if (normalizedIdempotencyKey is not null)
        {
            var existingResult = await TryResolveIdempotentRequestAsync(
                actor.UserId,
                normalizedIdempotencyKey,
                normalizedCommandType,
                distinctMeterIds,
                cancellationToken);
            if (existingResult is not null)
            {
                return existingResult;
            }
        }

        var meters = await dbContext.Meters
            .AsNoTracking()
            .Where(m => distinctMeterIds.Contains(m.MeterId))
            .Select(m => new { m.MeterId, m.MeterNumber, m.ZoneId, m.Status })
            .ToListAsync(cancellationToken);

        var metersById = meters.ToDictionary(m => m.MeterId);
        var missingMeterIds = distinctMeterIds.Where(id => !metersById.ContainsKey(id)).ToList();
        if (missingMeterIds.Count > 0)
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "meterIds",
                $"One or more selected meters were not found: {string.Join(", ", missingMeterIds)}.",
                "meters_not_found");
        }

        if (actor.IsZoneAdmin)
        {
            var foreignMeters = meters
                .Where(m => m.ZoneId != actor.ZoneId!.Value)
                .Select(m => m.MeterNumber)
                .ToList();

            if (foreignMeters.Count > 0)
            {
                await auditWriter.WriteIndependentAsync(
                    new AuditEntry(
                        actor.UserId,
                        "BulkCommand.Submit",
                        $"BulkCommand:{normalizedCommandType}",
                        "Rejected",
                        $"Cross-zone bulk command rejected for meters: {string.Join(", ", foreignMeters.Take(5))}."),
                    cancellationToken);

                return MutationResult<BulkCommandSubmissionResponse>.Forbidden(
                    "You do not have permission to issue commands to meters outside your assigned zone.",
                    "cross_zone_forbidden");
            }
        }

        var ineligibleMeters = meters
            .Where(m => !string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase))
            .Select(m => $"{m.MeterNumber} ({m.Status})")
            .ToList();

        if (ineligibleMeters.Count > 0)
        {
            return MutationResult<BulkCommandSubmissionResponse>.ValidationError(
                "meterIds",
                $"Only Active meters can receive commands. Ineligible meters: {string.Join(", ", ineligibleMeters)}.",
                "ineligible_meters");
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var correlationId = Guid.NewGuid();

        var batch = new BulkCommandRequest
        {
            CorrelationId = correlationId,
            IdempotencyKey = normalizedIdempotencyKey,
            RequestedByUserId = actor.UserId,
            RequestedByRole = actor.Role,
            ScopeZoneId = actor.IsZoneAdmin ? actor.ZoneId : null,
            CommandType = normalizedCommandType,
            TotalCount = distinctMeterIds.Count,
            Status = nameof(BulkCommandRequestStatus.Pending),
            CreatedAtUtc = utcNow
        };

        foreach (var meterId in distinctMeterIds)
        {
            batch.MeterCommands.Add(new MeterCommand
            {
                MeterId = meterId,
                CommandType = normalizedCommandType,
                Status = nameof(MeterCommandStatus.Pending),
                AttemptCount = 0
            });
        }

        await using (var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                dbContext.BulkCommandRequests.Add(batch);
                await dbContext.SaveChangesAsync(cancellationToken);

                auditWriter.Add(new AuditEntry(
                    actor.UserId,
                    "BulkCommand.Submit",
                    $"BulkCommandRequest:{batch.RequestId}",
                    "Success",
                    $"Submitted {normalizedCommandType} for {batch.TotalCount} meter(s). CorrelationId={correlationId}.",
                    utcNow));

                await dbContext.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
            }
            catch (DbUpdateException ex) when (
                normalizedIdempotencyKey is not null &&
                ex.InnerException is PostgresException pgEx &&
                pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
            {
                await transaction.RollbackAsync(cancellationToken);
                dbContext.ChangeTracker.Clear();

                var concurrentExisting = await TryResolveIdempotentRequestAsync(
                    actor.UserId,
                    normalizedIdempotencyKey,
                    normalizedCommandType,
                    distinctMeterIds,
                    cancellationToken);
                if (concurrentExisting is not null)
                {
                    return concurrentExisting;
                }

                throw;
            }
        }

        // Publish after commit without holding any database transaction open.
        var publishedCount = 0;
        foreach (var command in batch.MeterCommands)
        {
            var messageId = $"cmd-{command.CommandId}-1-{Guid.NewGuid():N}";
            var message = new MeterCommandMessage(
                MessageId: messageId,
                SchemaVersion: MeterCommandMessage.CurrentSchemaVersion,
                CorrelationId: batch.CorrelationId,
                CommandId: command.CommandId,
                BatchRequestId: batch.RequestId,
                MeterId: command.MeterId,
                CommandType: command.CommandType,
                OccurredAtUtc: utcNow);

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
                    "RabbitMQ publish threw exception for CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, MessageId={MessageId}, CorrelationId={CorrelationId}. Command remains Pending for recovery.",
                    command.CommandId,
                    batch.RequestId,
                    command.MeterId,
                    messageId,
                    batch.CorrelationId);
            }

            if (published)
            {
                publishedCount++;
                var queuedAt = timeProvider.GetUtcNow().UtcDateTime;

                // Conditional transition: never overwrite a newer Processing/Succeeded/Failed state
                // if the Worker already claimed or completed this command before this update ran.
                var updated = await dbContext.MeterCommands
                    .Where(c => c.CommandId == command.CommandId && c.Status == nameof(MeterCommandStatus.Pending))
                    .ExecuteUpdateAsync(
                        s => s
                            .SetProperty(c => c.Status, nameof(MeterCommandStatus.Queued))
                            .SetProperty(c => c.QueuedAtUtc, queuedAt)
                            .SetProperty(c => c.MessageId, messageId),
                        cancellationToken);

                if (updated == 0)
                {
                    logger.LogDebug(
                        "Skipped Pending->Queued transition for CommandId={CommandId}, RequestId={RequestId} because Worker already claimed or completed it.",
                        command.CommandId,
                        batch.RequestId);
                }
            }
            else
            {
                logger.LogWarning(
                    "RabbitMQ publish was not confirmed for CommandId={CommandId}, RequestId={RequestId}, MeterId={MeterId}, MessageId={MessageId}, CorrelationId={CorrelationId}. Command remains Pending for recovery.",
                    command.CommandId,
                    batch.RequestId,
                    command.MeterId,
                    messageId,
                    batch.CorrelationId);
            }
        }

        var latestStatus = await BulkCommandBatchAggregator.RecalculateBatchStatusAsync(
            dbContext,
            batch.RequestId,
            timeProvider.GetUtcNow().UtcDateTime,
            cancellationToken);

        logger.LogInformation(
            "Bulk command request persisted and dispatched (RequestId={RequestId}, CorrelationId={CorrelationId}, CommandType={CommandType}, TotalCount={TotalCount}, PublishedCount={PublishedCount}, Status={Status}).",
            batch.RequestId,
            batch.CorrelationId,
            batch.CommandType,
            batch.TotalCount,
            publishedCount,
            latestStatus ?? batch.Status);

        if (realtimeNotifier is not null)
        {
            var distinctZones = meters.Select(m => m.ZoneId).Distinct().ToList();
            var (scopeType, scopeId) = distinctZones.Count == 1
                ? (RealtimeConstants.Scopes.Zone, (int?)distinctZones[0])
                : (RealtimeConstants.Scopes.Enterprise, (int?)null);

            try
            {
                await realtimeNotifier.PublishInvalidationAsync(
                    new RealtimeInvalidationEvent(
                        EventType: RealtimeConstants.EventTypes.CommandStatusChanged,
                        ScopeType: scopeType,
                        ScopeId: scopeId,
                        EntityId: batch.RequestId,
                        OccurredAtUtc: timeProvider.GetUtcNow().UtcDateTime,
                        CorrelationId: batch.CorrelationId),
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
                    "Post-commit realtime invalidation failed for BulkCommandRequest {RequestId}.",
                    batch.RequestId);
            }
        }

        return MutationResult<BulkCommandSubmissionResponse>.Ok(new BulkCommandSubmissionResponse(
            RequestId: batch.RequestId,
            CorrelationId: batch.CorrelationId,
            CommandType: batch.CommandType,
            TotalCount: batch.TotalCount,
            Status: latestStatus ?? batch.Status,
            CreatedAtUtc: batch.CreatedAtUtc));
    }

    public async Task<ScopedReadResult<PagedResult<BulkCommandRequestDto>>> GetPagedRequestsAsync(
        BulkCommandPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var actor = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!actor.IsEnterpriseAdmin && !actor.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }

        var baseQuery = dbContext.BulkCommandRequests.AsNoTracking();

        if (actor.IsZoneAdmin)
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor, query.ZoneId);
            baseQuery = baseQuery.Where(r => r.ScopeZoneId == zoneId);
        }
        else if (query.ZoneId.HasValue)
        {
            var zoneExists = await dbContext.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == query.ZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<PagedResult<BulkCommandRequestDto>>.NotFound("Zone not found");
            }

            baseQuery = baseQuery.Where(r =>
                r.ScopeZoneId == query.ZoneId.Value ||
                (r.ScopeZoneId == null && r.MeterCommands.Any(c => c.Meter.ZoneId == query.ZoneId.Value)));
        }

        if (!string.IsNullOrWhiteSpace(query.CommandType))
        {
            var cmdType = query.CommandType.Trim();
            baseQuery = baseQuery.Where(r => r.CommandType == cmdType);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(r => r.Status == status);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = $"%{search}%";
            baseQuery = baseQuery.Where(r =>
                EF.Functions.ILike(r.RequestedByUser.FullName, pattern) ||
                EF.Functions.ILike(r.CommandType, pattern) ||
                EF.Functions.ILike(r.Status, pattern) ||
                EF.Functions.ILike(r.RequestId.ToString(), pattern) ||
                EF.Functions.ILike(r.CorrelationId.ToString(), pattern));
        }

        var desc = !string.Equals(query.SortDir?.Trim(), "asc", StringComparison.OrdinalIgnoreCase);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var orderedQuery = (sortBy, desc) switch
        {
            ("requestid", true) => baseQuery.OrderByDescending(r => r.RequestId),
            ("requestid", false) => baseQuery.OrderBy(r => r.RequestId),
            ("completedatutc", true) => baseQuery.OrderByDescending(r => r.CompletedAtUtc).ThenByDescending(r => r.RequestId),
            ("completedatutc", false) => baseQuery.OrderBy(r => r.CompletedAtUtc).ThenBy(r => r.RequestId),
            ("commandtype", true) => baseQuery.OrderByDescending(r => r.CommandType).ThenByDescending(r => r.RequestId),
            ("commandtype", false) => baseQuery.OrderBy(r => r.CommandType).ThenBy(r => r.RequestId),
            ("status", true) => baseQuery.OrderByDescending(r => r.Status).ThenByDescending(r => r.RequestId),
            ("status", false) => baseQuery.OrderBy(r => r.Status).ThenBy(r => r.RequestId),
            ("totalcount", true) => baseQuery.OrderByDescending(r => r.TotalCount).ThenByDescending(r => r.RequestId),
            ("totalcount", false) => baseQuery.OrderBy(r => r.TotalCount).ThenBy(r => r.RequestId),
            ("requestedbyname", true) => baseQuery.OrderByDescending(r => r.RequestedByUser.FullName).ThenByDescending(r => r.RequestId),
            ("requestedbyname", false) => baseQuery.OrderBy(r => r.RequestedByUser.FullName).ThenBy(r => r.RequestId),
            (_, false) => baseQuery.OrderBy(r => r.CreatedAtUtc).ThenBy(r => r.RequestId),
            _ => baseQuery.OrderByDescending(r => r.CreatedAtUtc).ThenByDescending(r => r.RequestId)
        };

        var projected = orderedQuery.Select(r => new BulkCommandRequestDto(
            r.RequestId,
            r.CorrelationId,
            r.RequestedByUserId,
            r.RequestedByUser.FullName,
            r.RequestedByRole,
            r.ScopeZoneId,
            r.CommandType,
            r.TotalCount,
            r.Status,
            r.CreatedAtUtc,
            r.CompletedAtUtc));

        return ScopedReadResult<PagedResult<BulkCommandRequestDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }

    public async Task<ScopedReadResult<BulkCommandSummaryDto>> GetRequestSummaryAsync(
        long requestId,
        CancellationToken cancellationToken = default)
    {
        if (requestId <= 0)
        {
            return ScopedReadResult<BulkCommandSummaryDto>.NotFound("Bulk command request not found");
        }

        var actor = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!actor.IsEnterpriseAdmin && !actor.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }

        var query = dbContext.BulkCommandRequests
            .AsNoTracking()
            .Where(r => r.RequestId == requestId);

        if (actor.IsZoneAdmin)
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
            query = query.Where(r => r.ScopeZoneId == zoneId);
        }

        var summary = await query
            .Select(r => new BulkCommandSummaryDto(
                r.RequestId,
                r.CorrelationId,
                r.CommandType,
                r.Status,
                r.TotalCount,
                r.MeterCommands.Count(c => c.Status == nameof(MeterCommandStatus.Pending)),
                r.MeterCommands.Count(c => c.Status == nameof(MeterCommandStatus.Queued)),
                r.MeterCommands.Count(c => c.Status == nameof(MeterCommandStatus.Processing)),
                r.MeterCommands.Count(c => c.Status == nameof(MeterCommandStatus.Succeeded)),
                r.MeterCommands.Count(c => c.Status == nameof(MeterCommandStatus.Failed)),
                r.CreatedAtUtc,
                r.CompletedAtUtc))
            .FirstOrDefaultAsync(cancellationToken);

        return summary is null
            ? ScopedReadResult<BulkCommandSummaryDto>.NotFound("Bulk command request not found")
            : ScopedReadResult<BulkCommandSummaryDto>.Ok(summary);
    }

    public async Task<ScopedReadResult<PagedResult<MeterCommandDto>>> GetPagedCommandsAsync(
        long requestId,
        MeterCommandPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        if (requestId <= 0)
        {
            return ScopedReadResult<PagedResult<MeterCommandDto>>.NotFound("Bulk command request not found");
        }

        var actor = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!actor.IsEnterpriseAdmin && !actor.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }

        var requestExistsQuery = dbContext.BulkCommandRequests
            .AsNoTracking()
            .Where(r => r.RequestId == requestId);

        int? authorizedZoneId = null;
        if (actor.IsZoneAdmin)
        {
            authorizedZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
            requestExistsQuery = requestExistsQuery.Where(r => r.ScopeZoneId == authorizedZoneId.Value);
        }

        var requestExists = await requestExistsQuery.AnyAsync(cancellationToken);
        if (!requestExists)
        {
            return ScopedReadResult<PagedResult<MeterCommandDto>>.NotFound("Bulk command request not found");
        }

        var commandsQuery = dbContext.MeterCommands
            .AsNoTracking()
            .Where(c => c.RequestId == requestId);

        if (authorizedZoneId.HasValue)
        {
            commandsQuery = commandsQuery.Where(c => c.Meter.ZoneId == authorizedZoneId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            commandsQuery = commandsQuery.Where(c => c.Status == status);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = $"%{search}%";
            commandsQuery = commandsQuery.Where(c =>
                EF.Functions.ILike(c.Meter.MeterNumber, pattern) ||
                (c.ResultSummary != null && EF.Functions.ILike(c.ResultSummary, pattern)) ||
                (c.ErrorMessage != null && EF.Functions.ILike(c.ErrorMessage, pattern)));
        }

        var asc = !string.Equals(query.SortDir?.Trim(), "desc", StringComparison.OrdinalIgnoreCase);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var orderedQuery = (sortBy, asc) switch
        {
            ("meterid", true) => commandsQuery.OrderBy(c => c.MeterId).ThenBy(c => c.CommandId),
            ("meterid", false) => commandsQuery.OrderByDescending(c => c.MeterId).ThenByDescending(c => c.CommandId),
            ("meternumber", true) => commandsQuery.OrderBy(c => c.Meter.MeterNumber).ThenBy(c => c.CommandId),
            ("meternumber", false) => commandsQuery.OrderByDescending(c => c.Meter.MeterNumber).ThenByDescending(c => c.CommandId),
            ("status", true) => commandsQuery.OrderBy(c => c.Status).ThenBy(c => c.CommandId),
            ("status", false) => commandsQuery.OrderByDescending(c => c.Status).ThenByDescending(c => c.CommandId),
            ("attemptcount", true) => commandsQuery.OrderBy(c => c.AttemptCount).ThenBy(c => c.CommandId),
            ("attemptcount", false) => commandsQuery.OrderByDescending(c => c.AttemptCount).ThenByDescending(c => c.CommandId),
            ("queuedatutc", true) => commandsQuery.OrderBy(c => c.QueuedAtUtc).ThenBy(c => c.CommandId),
            ("queuedatutc", false) => commandsQuery.OrderByDescending(c => c.QueuedAtUtc).ThenByDescending(c => c.CommandId),
            ("claimedatutc", true) => commandsQuery.OrderBy(c => c.ClaimedAtUtc).ThenBy(c => c.CommandId),
            ("claimedatutc", false) => commandsQuery.OrderByDescending(c => c.ClaimedAtUtc).ThenByDescending(c => c.CommandId),
            ("completedatutc", true) => commandsQuery.OrderBy(c => c.CompletedAtUtc).ThenBy(c => c.CommandId),
            ("completedatutc", false) => commandsQuery.OrderByDescending(c => c.CompletedAtUtc).ThenByDescending(c => c.CommandId),
            (_, false) => commandsQuery.OrderByDescending(c => c.CommandId),
            _ => commandsQuery.OrderBy(c => c.CommandId)
        };

        var projected = orderedQuery.Select(c => new MeterCommandDto(
            c.CommandId,
            c.RequestId,
            c.MeterId,
            c.Meter.MeterNumber,
            c.Meter.ZoneId,
            c.CommandType,
            c.Status,
            c.AttemptCount,
            c.ResultSummary,
            c.ResultPayloadJson,
            c.ErrorMessage,
            c.QueuedAtUtc,
            c.ClaimedAtUtc,
            c.CompletedAtUtc));

        return ScopedReadResult<PagedResult<MeterCommandDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }

    private async Task<MutationResult<BulkCommandSubmissionResponse>?> TryResolveIdempotentRequestAsync(
        int userId,
        string idempotencyKey,
        string commandType,
        IReadOnlyCollection<int> meterIds,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.BulkCommandRequests
            .AsNoTracking()
            .Where(r => r.RequestedByUserId == userId && r.IdempotencyKey == idempotencyKey)
            .Select(r => new
            {
                r.RequestId,
                r.CorrelationId,
                r.CommandType,
                r.TotalCount,
                r.Status,
                r.CreatedAtUtc,
                MeterIds = r.MeterCommands.Select(c => c.MeterId).ToList()
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (existing is null)
        {
            return null;
        }

        var sameCommandType = string.Equals(existing.CommandType, commandType, StringComparison.Ordinal);
        var sameMeters = existing.TotalCount == meterIds.Count &&
                         existing.MeterIds.ToHashSet().SetEquals(meterIds);

        if (!sameCommandType || !sameMeters)
        {
            return MutationResult<BulkCommandSubmissionResponse>.Conflict(
                "idempotency_key_conflict",
                "Idempotency key conflict.",
                "The provided IdempotencyKey was already used for a different bulk command request.");
        }

        return MutationResult<BulkCommandSubmissionResponse>.Ok(new BulkCommandSubmissionResponse(
            RequestId: existing.RequestId,
            CorrelationId: existing.CorrelationId,
            CommandType: existing.CommandType,
            TotalCount: existing.TotalCount,
            Status: existing.Status,
            CreatedAtUtc: existing.CreatedAtUtc));
    }

    private static bool TryParseCommandType(string? rawCommandType, out MeterCommandType commandType)
    {
        commandType = default;
        if (string.IsNullOrWhiteSpace(rawCommandType))
        {
            return false;
        }

        var trimmed = rawCommandType.Trim();
        if (int.TryParse(trimmed, out _))
        {
            return false;
        }

        return Enum.TryParse(trimmed, ignoreCase: true, out commandType) &&
               Enum.IsDefined(commandType);
    }
}
