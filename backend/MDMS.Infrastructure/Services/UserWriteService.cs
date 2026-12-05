using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class UserWriteService(
    MdmsDbContext dbContext,
    UserManager<User> userManager,
    SingleRoleAssignmentService singleRoleAssignmentService,
    IAccountProvisioningService accountProvisioningService,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter,
    TimeProvider timeProvider) : IUserWriteService
{
    public async Task<MutationResult<UserMutationResponse>> CreateAsync(
        CreateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireAdminOrZoneAdmin();

        var normalizedRole = MdmsRoles.Normalize(request.Role);
        if (normalizedRole is null)
        {
            return MutationResult<UserMutationResponse>.ValidationError(
                nameof(request.Role),
                $"Role must be one of: {string.Join(", ", MdmsRoles.All)}.");
        }

        int? targetZoneId = request.ZoneId;

        if (actor.IsEnterpriseAdmin)
        {
            if (normalizedRole == MdmsRoles.Consumer)
            {
                await auditWriter.WriteIndependentAsync(
                    new AuditEntry(actor.UserId, "User.Provision", "User:NewConsumer", "Rejected", "Enterprise Admin cannot create customer accounts."),
                    cancellationToken);
                return MutationResult<UserMutationResponse>.Forbidden(
                    "Enterprise administrators cannot create customer accounts. Zone administrators provision customers within their assigned zone.",
                    "enterprise_cannot_create_customer");
            }
        }
        else if (actor.IsZoneAdmin)
        {
            var authorizedZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor, request.ZoneId);
            if (normalizedRole != MdmsRoles.Consumer)
            {
                await auditWriter.WriteIndependentAsync(
                    new AuditEntry(actor.UserId, "User.Provision", $"Zone:{authorizedZoneId}", "Rejected", $"Zone Admin cannot create {normalizedRole} accounts."),
                    cancellationToken);
                return MutationResult<UserMutationResponse>.Forbidden(
                    "Zone administrators can only create customer accounts within their assigned zone.");
            }
            targetZoneId = authorizedZoneId;
        }

        var result = await accountProvisioningService.ProvisionUserAsync(
            new ProvisionUserCommand(
                request.FullName,
                request.Email,
                request.Phone,
                normalizedRole,
                targetZoneId,
                actor.UserId,
                request.ClientApp),
            cancellationToken);

        if (!result.Succeeded || result.Value is null)
        {
            return MutationResult<UserMutationResponse>.Fail(
                result.Error!.StatusCode,
                result.Error.ErrorCode,
                result.Error.Title,
                result.Error.Detail,
                result.Error.FieldErrors);
        }

        return MutationResult<UserMutationResponse>.Ok(new UserMutationResponse(
            result.Value.User,
            result.Value.EmailDeliveryStatus,
            result.Value.EmailDeliveryMessage));
    }

    public async Task<MutationResult<UserMutationResponse>> UpdateAsync(
        int userId,
        UpdateUserRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireAdminOrZoneAdmin();

        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return MutationResult<UserMutationResponse>.NotFound("User not found.");
        }

        var currentRoles = await userManager.GetRolesAsync(user);
        var currentRole = currentRoles.FirstOrDefault() ?? MdmsRoles.Consumer;

        if (actor.IsZoneAdmin)
        {
            var actorZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
            if (user.ZoneId != actorZoneId)
            {
                return MutationResult<UserMutationResponse>.NotFound("User not found.");
            }

            if (currentRole != MdmsRoles.Consumer)
            {
                return MutationResult<UserMutationResponse>.Forbidden(
                    "Zone administrators can only edit customer accounts in their assigned zone.");
            }

            if (!string.IsNullOrWhiteSpace(request.Role) &&
                !string.Equals(request.Role.Trim(), MdmsRoles.Consumer, StringComparison.OrdinalIgnoreCase))
            {
                return MutationResult<UserMutationResponse>.Forbidden(
                    "Zone administrators cannot change user roles.");
            }

            if (request.ZoneId.HasValue && request.ZoneId.Value != actorZoneId)
            {
                return MutationResult<UserMutationResponse>.Forbidden(
                    "Zone administrators cannot move customers to another zone.");
            }
        }

        if (request.ExpectedUpdatedAt.HasValue &&
            user.UpdatedAt.HasValue &&
            user.UpdatedAt.Value != request.ExpectedUpdatedAt.Value)
        {
            throw new ConcurrencyConflictException("The user record was modified by another request.");
        }

        var targetRole = currentRole;
        if (!string.IsNullOrWhiteSpace(request.Role))
        {
            var normalizedRole = MdmsRoles.Normalize(request.Role);
            if (normalizedRole is null)
            {
                return MutationResult<UserMutationResponse>.ValidationError(
                    nameof(request.Role),
                    $"Role must be one of: {string.Join(", ", MdmsRoles.All)}.");
            }
            targetRole = normalizedRole;
        }

        if (actor.IsEnterpriseAdmin &&
            currentRole != targetRole &&
            (currentRole == MdmsRoles.Consumer || targetRole == MdmsRoles.Consumer))
        {
            return MutationResult<UserMutationResponse>.ValidationError(
                nameof(request.Role),
                "Cannot convert between Consumer and administrator roles.");
        }

        var targetZoneId = request.ZoneId ?? user.ZoneId;
        if (targetRole == MdmsRoles.EnterpriseAdmin)
        {
            if (request.ZoneId.HasValue)
            {
                return MutationResult<UserMutationResponse>.ValidationError(
                    nameof(request.ZoneId),
                    "Enterprise administrators cannot be assigned to a zone.");
            }
            targetZoneId = null;
        }
        else
        {
            if (!targetZoneId.HasValue)
            {
                return MutationResult<UserMutationResponse>.ValidationError(
                    nameof(request.ZoneId),
                    $"{targetRole} accounts must be assigned to a zone.");
            }

            var zoneExists = await dbContext.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == targetZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return MutationResult<UserMutationResponse>.NotFound("Target zone not found.");
            }
        }

        if (currentRole == MdmsRoles.EnterpriseAdmin &&
            targetRole != MdmsRoles.EnterpriseAdmin &&
            string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase) &&
            await IsLastActiveEnterpriseAdminAsync(user.Id, cancellationToken))
        {
            return MutationResult<UserMutationResponse>.Conflict(
                "last_enterprise_admin",
                "Last enterprise administrator.",
                "Cannot change the role of the last active Enterprise Administrator.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        user.FullName = request.FullName.Trim();
        user.PhoneNumber = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();
        user.ZoneId = targetZoneId;
        user.UpdatedAt = utcNow;

        if (currentRole != targetRole)
        {
            var roleResult = await singleRoleAssignmentService.SetSingleRoleAsync(user, targetRole, cancellationToken);
            if (!roleResult.Succeeded)
            {
                await transaction.RollbackAsync(cancellationToken);
                return MutationResult<UserMutationResponse>.ValidationError(
                    nameof(request.Role),
                    "Failed to update user role.");
            }
        }

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "User.Update",
            $"User:{user.Id}",
            "Success",
            $"Updated user '{user.Email}' (Role={targetRole}, ZoneId={targetZoneId?.ToString() ?? "None"})."));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ConcurrencyConflictException("The user record was modified by another request.", ex);
        }

        return MutationResult<UserMutationResponse>.Ok(new UserMutationResponse(ToDto(user, targetRole)));
    }

    public async Task<MutationResult<UserMutationResponse>> UpdateStatusAsync(
        int userId,
        UpdateUserStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireAdminOrZoneAdmin();

        var normalizedStatus = NormalizeAccountStatus(request.Status);
        if (normalizedStatus is null)
        {
            return MutationResult<UserMutationResponse>.ValidationError(
                nameof(request.Status),
                "Status must be 'Active' or 'Deactivated'.");
        }

        if (userId == actor.UserId && normalizedStatus == "Deactivated")
        {
            return MutationResult<UserMutationResponse>.Conflict(
                "cannot_deactivate_self",
                "Self-deactivation prohibited.",
                "You cannot deactivate your own active account.");
        }

        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return MutationResult<UserMutationResponse>.NotFound("User not found.");
        }

        var roles = await userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? MdmsRoles.Consumer;

        if (actor.IsZoneAdmin)
        {
            var actorZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
            if (user.ZoneId != actorZoneId)
            {
                return MutationResult<UserMutationResponse>.NotFound("User not found.");
            }

            if (role != MdmsRoles.Consumer)
            {
                return MutationResult<UserMutationResponse>.Forbidden(
                    "Zone administrators can only change status for customer accounts in their assigned zone.");
            }
        }

        if (normalizedStatus == "Deactivated" &&
            role == MdmsRoles.EnterpriseAdmin &&
            string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase) &&
            await IsLastActiveEnterpriseAdminAsync(user.Id, cancellationToken))
        {
            return MutationResult<UserMutationResponse>.Conflict(
                "last_enterprise_admin",
                "Last enterprise administrator.",
                "Cannot deactivate the last active Enterprise Administrator.");
        }

        if (normalizedStatus == "Active")
        {
            if (!await userManager.HasPasswordAsync(user))
            {
                return MutationResult<UserMutationResponse>.Conflict(
                    "password_setup_required",
                    "Password setup incomplete.",
                    "This user has not completed initial password setup. Resend their setup link instead.");
            }

            if (user.ZoneId.HasValue)
            {
                var zoneStatus = await dbContext.Zones
                    .AsNoTracking()
                    .Where(z => z.ZoneId == user.ZoneId.Value)
                    .Select(z => z.Status)
                    .FirstOrDefaultAsync(cancellationToken);
                if (!string.Equals(zoneStatus, "Active", StringComparison.OrdinalIgnoreCase))
                {
                    return MutationResult<UserMutationResponse>.Conflict(
                        "zone_inactive",
                        "Zone inactive.",
                        "Cannot activate a user assigned to a deactivated zone.");
                }
            }
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        var affectedMeters = 0;
        if (normalizedStatus == "Deactivated")
        {
            user.Status = "Deactivated";
            user.DeactivatedAt = utcNow;
            user.DeactivatedByUserId = actor.UserId;
            user.DeactivationReason = string.IsNullOrWhiteSpace(request.Reason) ? null : request.Reason.Trim();
            user.UpdatedAt = utcNow;

            var meters = await dbContext.Meters
                .Where(m => m.OwnerUserId == user.Id && m.Status != "Deactivated")
                .ToListAsync(cancellationToken);
            foreach (var meter in meters)
            {
                meter.Status = "Deactivated";
            }
            affectedMeters = meters.Count;
        }
        else
        {
            user.Status = "Active";
            user.DeactivatedAt = null;
            user.DeactivatedByUserId = null;
            user.DeactivationReason = null;
            user.UpdatedAt = utcNow;
        }

        var openHistories = await dbContext.UserStatusHistories
            .Where(h => h.UserId == user.Id && h.EffectiveTo == null)
            .ToListAsync(cancellationToken);
        foreach (var history in openHistories)
        {
            history.EffectiveTo = utcNow;
        }

        dbContext.UserStatusHistories.Add(new UserStatusHistory
        {
            UserId = user.Id,
            Status = normalizedStatus,
            EffectiveFrom = utcNow,
            Notes = string.IsNullOrWhiteSpace(request.Reason)
                ? $"Account status changed to {normalizedStatus}."
                : request.Reason.Trim(),
            ChangedByUserId = actor.UserId
        });

        var action = normalizedStatus == "Active" ? "User.Activate" : "User.Deactivate";
        auditWriter.Add(new AuditEntry(
            actor.UserId,
            action,
            $"User:{user.Id}",
            "Success",
            $"Set user status to {normalizedStatus}. AffectedMeters={affectedMeters}."));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ConcurrencyConflictException("The user record was modified by another request.", ex);
        }

        return MutationResult<UserMutationResponse>.Ok(new UserMutationResponse(
            ToDto(user, role),
            AffectedMeterCount: affectedMeters));
    }

    public async Task<MutationResult<UserMutationResponse>> ResendSetupLinkAsync(
        int userId,
        ResendSetupRequest? request,
        CancellationToken cancellationToken = default)
    {
        var actor = RequireAdminOrZoneAdmin();

        if (actor.IsZoneAdmin)
        {
            var actorZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
            var target = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == userId)
                .Select(u => new { u.Id, u.ZoneId })
                .FirstOrDefaultAsync(cancellationToken);

            if (target is null || target.ZoneId != actorZoneId)
            {
                return MutationResult<UserMutationResponse>.NotFound("User not found.");
            }
        }

        var result = await accountProvisioningService.ResendSetupLinkAsync(
            userId,
            actor.UserId,
            request?.ClientApp,
            cancellationToken);

        if (!result.Succeeded || result.Value is null)
        {
            return MutationResult<UserMutationResponse>.Fail(
                result.Error!.StatusCode,
                result.Error.ErrorCode,
                result.Error.Title,
                result.Error.Detail,
                result.Error.FieldErrors);
        }

        return MutationResult<UserMutationResponse>.Ok(new UserMutationResponse(
            result.Value.User,
            result.Value.EmailDeliveryStatus,
            result.Value.EmailDeliveryMessage));
    }

    private CurrentUserContext RequireAdminOrZoneAdmin()
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin && !currentUser.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }
        return currentUser;
    }

    private async Task<bool> IsLastActiveEnterpriseAdminAsync(int userId, CancellationToken cancellationToken)
    {
        var enterpriseRoleId = await dbContext.Roles
            .AsNoTracking()
            .Where(r => r.Name == MdmsRoles.EnterpriseAdmin)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (enterpriseRoleId == 0)
        {
            return false;
        }

        var otherActiveAdmins = await dbContext.Users
            .AsNoTracking()
            .CountAsync(u =>
                u.Id != userId &&
                u.Status == "Active" &&
                dbContext.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == enterpriseRoleId),
                cancellationToken);

        return otherActiveAdmins == 0;
    }

    private static string? NormalizeAccountStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        if (string.Equals(status.Trim(), "Active", StringComparison.OrdinalIgnoreCase)) return "Active";
        if (string.Equals(status.Trim(), "Deactivated", StringComparison.OrdinalIgnoreCase)) return "Deactivated";
        return null;
    }

    private static UserDto ToDto(User user, string role)
        => new(user.Id, user.FullName, user.Email ?? string.Empty, user.PhoneNumber, role, user.Status, user.ZoneId, user.CreatedAt);
}
