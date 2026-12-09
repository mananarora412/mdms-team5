using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Domain.Constants;
using MDMS.Infrastructure.Identity;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MDMS.API.Realtime;

/// <summary>
/// Authenticated, scope-aware SignalR hub for minimal real-time invalidation events.
/// Group membership is assigned exclusively server-side from verified database-backed identity.
/// </summary>
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public sealed class MdmsHub(
    CurrentUserService currentUserService,
    ILogger<MdmsHub> logger) : Hub<IMdmsHubClient>
{
    /// <summary>Revalidates the live connection against current account and inactivity policy without recording activity.</summary>
    public async Task ValidateSession()
    {
        var sub = Context.User?.FindFirstValue(JwtRegisteredClaimNames.Sub);
        if (!int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId) || userId <= 0)
        {
            Context.Abort();
            throw new HubException("session_expired");
        }

        var resolution = await currentUserService.ResolveAndCacheFreshAsync(
            userId,
            Context.User?.FindFirstValue("sst"),
            Context.ConnectionAborted);
        if (resolution.Outcome != CurrentUserValidationOutcome.Valid || resolution.Context is null)
        {
            logger.LogInformation(
                "SignalR connection {ConnectionId} closed for UserId={UserId}: live session validation returned {Outcome}.",
                Context.ConnectionId,
                userId,
                resolution.Outcome);
            Context.Abort();
            throw new HubException("session_expired");
        }
    }

    public override async Task OnConnectedAsync()
    {
        var currentUser = currentUserService.CurrentUser;
        if (currentUser is null)
        {
            var sub = Context.User?.FindFirstValue(JwtRegisteredClaimNames.Sub);
            if (!int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId) ||
                userId <= 0)
            {
                logger.LogWarning(
                    "SignalR connection {ConnectionId} aborted: missing or invalid subject claim.",
                    Context.ConnectionId);
                Context.Abort();
                return;
            }

            var tokenSst = Context.User?.FindFirstValue("sst");
            var resolution = await currentUserService.ResolveAndCacheAsync(
                userId,
                tokenSst,
                Context.ConnectionAborted);

            if (resolution.Outcome != CurrentUserValidationOutcome.Valid || resolution.Context is null)
            {
                logger.LogWarning(
                    "SignalR connection {ConnectionId} aborted for UserId={UserId}: validation outcome {Outcome}.",
                    Context.ConnectionId,
                    userId,
                    resolution.Outcome);
                Context.Abort();
                return;
            }

            currentUser = resolution.Context;
        }

        if (!string.Equals(currentUser.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "SignalR connection {ConnectionId} aborted for UserId={UserId}: account status is '{Status}'.",
                Context.ConnectionId,
                currentUser.UserId,
                currentUser.Status);
            Context.Abort();
            return;
        }

        var groupName = ResolveGroupForUser(currentUser);
        if (groupName is null)
        {
            logger.LogWarning(
                "SignalR connection {ConnectionId} aborted for UserId={UserId}: invalid role '{Role}' or missing zone assignment.",
                Context.ConnectionId,
                currentUser.UserId,
                currentUser.Role);
            Context.Abort();
            return;
        }

        await Groups.AddToGroupAsync(Context.ConnectionId, groupName, Context.ConnectionAborted);

        logger.LogInformation(
            "SignalR connection {ConnectionId} joined group {GroupName} for UserId={UserId} ({Role}).",
            Context.ConnectionId,
            groupName,
            currentUser.UserId,
            currentUser.Role);

        await base.OnConnectedAsync();
    }

    public override Task OnDisconnectedAsync(Exception? exception)
    {
        if (exception is not null)
        {
            logger.LogDebug(
                exception,
                "SignalR connection {ConnectionId} disconnected with error.",
                Context.ConnectionId);
        }

        return base.OnDisconnectedAsync(exception);
    }

    public static string? ResolveGroupForUser(CurrentUserContext user)
    {
        if (string.Equals(user.Role, MdmsRoles.EnterpriseAdmin, StringComparison.Ordinal))
        {
            return MdmsHubGroups.EnterpriseAdmin;
        }

        if (string.Equals(user.Role, MdmsRoles.ZoneAdmin, StringComparison.Ordinal))
        {
            return user.ZoneId is > 0 ? MdmsHubGroups.Zone(user.ZoneId.Value) : null;
        }

        if (string.Equals(user.Role, MdmsRoles.Consumer, StringComparison.Ordinal))
        {
            return user.UserId > 0 ? MdmsHubGroups.User(user.UserId) : null;
        }

        return null;
    }
}
