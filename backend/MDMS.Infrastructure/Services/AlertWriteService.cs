using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class AlertWriteService(
    MdmsDbContext dbContext,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter,
    IBusinessEventPublisher eventPublisher,
    TimeProvider timeProvider,
    IRolePermissionEvaluator? rolePermissionEvaluator = null) : IAlertWriteService
{
    public async Task<MutationResult<AlertDto>> UpdateStatusAsync(
        int alertId,
        UpdateAlertStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = currentUserService.GetRequiredUser();

        if (actor.IsConsumer)
        {
            throw new ForbiddenAccessException();
        }

        var targetStatus = NormalizeTargetStatus(request.Status);
        if (targetStatus is null)
        {
            return MutationResult<AlertDto>.ValidationError(
                nameof(request.Status),
                "Status must be one of: Acknowledged, Resolved.");
        }

        if (rolePermissionEvaluator is not null)
        {
            var requiredPermission = targetStatus == "Acknowledged"
                ? RolePermissionKeys.AlertsAcknowledge
                : RolePermissionKeys.AlertsResolve;
            await rolePermissionEvaluator.EnsureGrantedAsync(actor, requiredPermission, cancellationToken);
        }

        var alert = await dbContext.Alerts
            .Include(a => a.Meter)
                .ThenInclude(m => m!.User)
            .FirstOrDefaultAsync(a => a.AlertId == alertId, cancellationToken);

        if (alert is null)
        {
            return MutationResult<AlertDto>.NotFound("Alert not found.");
        }

        if (actor.IsZoneAdmin)
        {
            AuthorizationScopeHelper.RejectForeignZoneParameter(actor, alert.ZoneId);
        }

        var previousStatus = alert.Status;
        var validTransition = (previousStatus, targetStatus) switch
        {
            ("Open", "Acknowledged") => true,
            ("Open", "Resolved") => true,
            ("Acknowledged", "Resolved") => true,
            _ => false
        };

        if (!validTransition)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    actor.UserId,
                    "Alert.StatusChange",
                    $"Alert:{alert.AlertId}",
                    "Rejected",
                    $"Invalid transition from '{previousStatus}' to '{targetStatus}'."),
                cancellationToken);

            return MutationResult<AlertDto>.Conflict(
                "invalid_alert_transition",
                "Invalid alert status transition.",
                $"Alert in status '{previousStatus}' cannot transition to '{targetStatus}'.");
        }

        alert.Status = targetStatus;
        var changedAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        if (targetStatus == "Acknowledged")
        {
            alert.AcknowledgedByUserId = actor.UserId;
            alert.AcknowledgedAtUtc = changedAtUtc;
        }
        else
        {
            alert.ResolvedByUserId = actor.UserId;
            alert.ResolvedAtUtc = changedAtUtc;
            alert.ResolutionNote = string.IsNullOrWhiteSpace(request.Notes) ? null : request.Notes.Trim();
        }
        var notesSuffix = string.IsNullOrWhiteSpace(request.Notes)
            ? string.Empty
            : $" Notes: {request.Notes.Trim()}";

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "Alert.StatusChange",
            $"Alert:{alert.AlertId}",
            "Success",
            $"Transitioned alert from '{previousStatus}' to '{targetStatus}'.{notesSuffix}"));

        eventPublisher.Stage(new BusinessEventEnvelope<AlertLifecycleChangedPayload>(
            EventId: $"alert-status:{alert.AlertId}:{Guid.NewGuid():N}",
            EventType: "AlertLifecycleChanged",
            SchemaVersion: 1,
            OccurredAtUtc: changedAtUtc,
            CorrelationId: Guid.NewGuid(),
            Payload: new AlertLifecycleChangedPayload(
                alert.AlertId,
                alert.ZoneId,
                alert.MeterId,
                actor.UserId,
                previousStatus,
                targetStatus,
                targetStatus == "Resolved" ? alert.ResolutionNote : request.Notes?.Trim(),
                changedAtUtc)));

        await dbContext.SaveChangesAsync(cancellationToken);

        return MutationResult<AlertDto>.Ok(new AlertDto(
            alert.AlertId,
            alert.ZoneId,
            alert.MeterId,
            alert.Title,
            alert.Description,
            alert.Severity,
            alert.Status,
            alert.CreatedAt,
            alert.RuleType,
            alert.ObservedValue,
            alert.ThresholdValue,
            alert.EvaluationWindowStartUtc,
            alert.EvaluationWindowEndUtc,
            alert.AcknowledgedByUserId,
            alert.AcknowledgedAtUtc,
            alert.ResolvedByUserId,
            alert.ResolvedAtUtc,
            alert.ResolutionNote,
            alert.Meter?.MeterNumber,
            alert.Meter?.OwnerUserId,
            alert.Meter?.User.FullName));
    }

    private static string? NormalizeTargetStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        return status.Trim().ToLowerInvariant() switch
        {
            "acknowledged" => "Acknowledged",
            "resolved" => "Resolved",
            _ => null
        };
    }
}
