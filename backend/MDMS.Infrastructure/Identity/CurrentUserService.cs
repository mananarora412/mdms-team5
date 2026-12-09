using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Identity;

public enum CurrentUserValidationOutcome
{
    Valid,
    AccountNotFound,
    AccountInactive,
    SecurityStampMismatch,
    SessionExpired,
    InvalidRoleAssignment,
    ZoneAssignmentMissing
}

public sealed record CurrentUserResolutionResult(
    CurrentUserValidationOutcome Outcome,
    CurrentUserContext? Context);

/// <summary>
/// Scoped per-request current-user resolver and cache backed by PostgreSQL.
/// </summary>
public sealed class CurrentUserService(
    MdmsDbContext dbContext,
    TimeProvider? timeProvider = null) : ICurrentUserService
{
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;
    private CurrentUserContext? _currentUser;

    public CurrentUserContext? CurrentUser => _currentUser;

    public bool IsAuthenticated => _currentUser is not null;

    public CurrentUserContext GetRequiredUser() =>
        _currentUser ?? throw new UnauthorizedAccessException("An authenticated active user context is required.");

    public async Task<CurrentUserResolutionResult> ResolveAndCacheAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => await ResolveAndCacheAsync(userId, null, cancellationToken);

    public async Task<CurrentUserResolutionResult> ResolveAndCacheAsync(
        int userId,
        string? tokenSecurityStampFingerprint,
        CancellationToken cancellationToken = default)
        => await ResolveAndCacheAsync(userId, tokenSecurityStampFingerprint, forceRefresh: false, cancellationToken);

    public async Task<CurrentUserResolutionResult> ResolveAndCacheFreshAsync(
        int userId,
        string? tokenSecurityStampFingerprint,
        CancellationToken cancellationToken = default)
        => await ResolveAndCacheAsync(userId, tokenSecurityStampFingerprint, forceRefresh: true, cancellationToken);

    private async Task<CurrentUserResolutionResult> ResolveAndCacheAsync(
        int userId,
        string? tokenSecurityStampFingerprint,
        bool forceRefresh,
        CancellationToken cancellationToken)
    {
        if (!forceRefresh && _currentUser is not null && _currentUser.UserId == userId)
        {
            return new CurrentUserResolutionResult(CurrentUserValidationOutcome.Valid, _currentUser);
        }

        _currentUser = null;

        var user = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.Id, u.Status, u.ZoneId, u.SecurityStamp, u.LastActivityAtUtc })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return new CurrentUserResolutionResult(CurrentUserValidationOutcome.AccountNotFound, null);
        }

        if (!string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return new CurrentUserResolutionResult(CurrentUserValidationOutcome.AccountInactive, null);
        }

        if (!string.IsNullOrWhiteSpace(tokenSecurityStampFingerprint))
        {
            if (string.IsNullOrEmpty(user.SecurityStamp) ||
                !string.Equals(
                    tokenSecurityStampFingerprint,
                    JwtTokenService.ComputeStampFingerprint(user.SecurityStamp),
                    StringComparison.Ordinal))
            {
                return new CurrentUserResolutionResult(CurrentUserValidationOutcome.SecurityStampMismatch, null);
            }
        }

        if (user.LastActivityAtUtc.HasValue)
        {
            var autoLogoutMinutes = await dbContext.EnterpriseSettings
                .AsNoTracking()
                .OrderBy(e => e.SettingId)
                .Select(e => e.AutoLogoutTimer)
                .FirstOrDefaultAsync(cancellationToken);

            if (autoLogoutMinutes is > 0)
            {
                var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
                if (nowUtc - user.LastActivityAtUtc.Value >= TimeSpan.FromMinutes(autoLogoutMinutes.Value))
                {
                    return new CurrentUserResolutionResult(CurrentUserValidationOutcome.SessionExpired, null);
                }
            }
        }

        var roles = await (
                from ur in dbContext.UserRoles.AsNoTracking()
                join r in dbContext.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where ur.UserId == userId && r.Name != null
                select r.Name!)
            .ToListAsync(cancellationToken);

        if (roles.Count != 1 || !MdmsRoles.IsValid(roles[0]))
        {
            return new CurrentUserResolutionResult(CurrentUserValidationOutcome.InvalidRoleAssignment, null);
        }

        var role = roles[0];
        if (string.Equals(role, MdmsRoles.ZoneAdmin, StringComparison.Ordinal) && !user.ZoneId.HasValue)
        {
            return new CurrentUserResolutionResult(CurrentUserValidationOutcome.ZoneAssignmentMissing, null);
        }

        _currentUser = new CurrentUserContext(user.Id, role, user.ZoneId, user.Status);
        return new CurrentUserResolutionResult(CurrentUserValidationOutcome.Valid, _currentUser);
    }
}
