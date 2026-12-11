using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.SignalR;

namespace MDMS.API.Realtime;

/// <summary>
/// API-side <see cref="IRealtimeNotifier"/> implementation that routes minimal invalidation messages
/// strictly to authorized server-assigned SignalR groups.
/// </summary>
public sealed class SignalRRealtimeNotifier(
    IHubContext<MdmsHub, IMdmsHubClient> hubContext,
    ILogger<SignalRRealtimeNotifier> logger) : IRealtimeNotifier
{
    public async Task PublishInvalidationAsync(
        RealtimeInvalidationEvent invalidation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invalidation);

        if (string.IsNullOrWhiteSpace(invalidation.EventType) ||
            string.IsNullOrWhiteSpace(invalidation.ScopeType))
        {
            logger.LogWarning(
                "Skipped SignalR invalidation with missing EventType or ScopeType (CorrelationId={CorrelationId}).",
                invalidation.CorrelationId);
            return;
        }

        var targetGroups = ResolveTargetGroups(invalidation);
        if (string.Equals(invalidation.EventType, RealtimeConstants.EventTypes.PermissionsChanged, StringComparison.OrdinalIgnoreCase))
        {
            // This payload contains no grants. All clients refetch their own effective grants from /api/auth/me.
            await hubContext.Clients.All.Invalidate(new SignalRInvalidationMessage(
                invalidation.EventType,
                invalidation.ScopeType,
                null,
                null,
                invalidation.OccurredAtUtc));
            return;
        }
        if (targetGroups.Count == 0)
        {
            logger.LogWarning(
                "Skipped SignalR invalidation for EventType={EventType}, ScopeType={ScopeType}, ScopeId={ScopeId} (CorrelationId={CorrelationId}): no authorized target groups.",
                invalidation.EventType,
                invalidation.ScopeType,
                invalidation.ScopeId,
                invalidation.CorrelationId);
            return;
        }

        var message = new SignalRInvalidationMessage(
            EventType: invalidation.EventType,
            ScopeType: invalidation.ScopeType,
            ScopeId: invalidation.ScopeId,
            EntityId: invalidation.EntityId,
            OccurredAtUtc: invalidation.OccurredAtUtc);

        await hubContext.Clients.Groups(targetGroups).Invalidate(message);
    }

    public static IReadOnlyList<string> ResolveTargetGroups(RealtimeInvalidationEvent invalidation)
    {
        if (string.Equals(invalidation.ScopeType, RealtimeConstants.Scopes.Enterprise, StringComparison.OrdinalIgnoreCase))
        {
            return [MdmsHubGroups.EnterpriseAdmin];
        }

        if (string.Equals(invalidation.ScopeType, RealtimeConstants.Scopes.Zone, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(invalidation.ScopeType, RealtimeConstants.Scopes.Meter, StringComparison.OrdinalIgnoreCase))
        {
            if (invalidation.ScopeId is not > 0)
            {
                return [];
            }

            return
            [
                MdmsHubGroups.EnterpriseAdmin,
                MdmsHubGroups.Zone(invalidation.ScopeId.Value)
            ];
        }

        if (string.Equals(invalidation.ScopeType, RealtimeConstants.Scopes.User, StringComparison.OrdinalIgnoreCase))
        {
            if (invalidation.ScopeId is not > 0)
            {
                return [];
            }

            if (invalidation.EventType.StartsWith("Notification", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(invalidation.EventType, RealtimeConstants.EventTypes.ReadingIngested, StringComparison.OrdinalIgnoreCase))
            {
                return [MdmsHubGroups.User(invalidation.ScopeId.Value)];
            }

            return
            [
                MdmsHubGroups.EnterpriseAdmin,
                MdmsHubGroups.User(invalidation.ScopeId.Value)
            ];
        }

        return [];
    }
}
