using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class AlertWriteService(
    MdmsDbContext dbContext,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter) : IAlertWriteService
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

        var alert = await dbContext.Alerts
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
        var notesSuffix = string.IsNullOrWhiteSpace(request.Notes)
            ? string.Empty
            : $" Notes: {request.Notes.Trim()}";

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "Alert.StatusChange",
            $"Alert:{alert.AlertId}",
            "Success",
            $"Transitioned alert from '{previousStatus}' to '{targetStatus}'.{notesSuffix}"));

        await dbContext.SaveChangesAsync(cancellationToken);

        return MutationResult<AlertDto>.Ok(new AlertDto(
            alert.AlertId,
            alert.ZoneId,
            alert.MeterId,
            alert.Title,
            alert.Description,
            alert.Severity,
            alert.Status,
            alert.CreatedAt));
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
