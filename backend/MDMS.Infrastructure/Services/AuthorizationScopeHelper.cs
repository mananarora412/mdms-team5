using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Centralizes role and resource-scope enforcement for Infrastructure read services.
/// </summary>
internal static class AuthorizationScopeHelper
{
    public static CurrentUserContext ResolveScopeUser(ICurrentUserService currentUserService)
    {
        ArgumentNullException.ThrowIfNull(currentUserService);
        return currentUserService.GetRequiredUser();
    }

    public static int RequireAuthorizedZoneId(CurrentUserContext user, int? requestedZoneId = null)
    {
        if (!user.ZoneId.HasValue)
        {
            throw new ForbiddenAccessException(
                "Zone administrator does not have an assigned zone.",
                "zone_assignment_missing");
        }

        if (requestedZoneId.HasValue && requestedZoneId.Value != user.ZoneId.Value)
        {
            throw new ForbiddenAccessException("You do not have permission to access another zone's resources.");
        }

        return user.ZoneId.Value;
    }

    public static int RequireAuthorizedUserId(CurrentUserContext user, int? requestedUserId = null)
    {
        if (requestedUserId.HasValue && requestedUserId.Value != user.UserId)
        {
            throw new ForbiddenAccessException("You do not have permission to access another user's resources.");
        }

        return user.UserId;
    }

    public static void RejectForeignZoneParameter(CurrentUserContext user, int? requestedZoneId)
    {
        if (requestedZoneId.HasValue && (!user.ZoneId.HasValue || requestedZoneId.Value != user.ZoneId.Value))
        {
            throw new ForbiddenAccessException("You do not have permission to access another zone's resources.");
        }
    }
}
