using System.Globalization;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class ProfileService(
    MdmsDbContext dbContext,
    UserManager<User> userManager,
    ICurrentUserService currentUserService,
    IJwtTokenService jwtTokenService,
    IAuditWriter auditWriter,
    TimeProvider timeProvider,
    IRolePermissionEvaluator? rolePermissionEvaluator = null) : IProfileService
{
    public async Task<MutationResult<UserProfileDto>> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();
        var profile = await LoadProfileDtoAsync(actor.UserId, actor.Role, cancellationToken);
        return profile is null
            ? MutationResult<UserProfileDto>.NotFound("User not found.")
            : MutationResult<UserProfileDto>.Ok(profile);
    }

    public async Task<MutationResult<UserProfileDto>> UpdateProfileAsync(
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = currentUserService.GetRequiredUser();

        var fullName = request.FullName.Trim();
        var email = request.Email.Trim();
        var phone = string.IsNullOrWhiteSpace(request.Phone) ? null : request.Phone.Trim();

        if (string.IsNullOrWhiteSpace(fullName))
        {
            return MutationResult<UserProfileDto>.ValidationError(nameof(request.FullName), "Full name is required.");
        }

        if (string.IsNullOrWhiteSpace(email))
        {
            return MutationResult<UserProfileDto>.ValidationError(nameof(request.Email), "Email is required.");
        }

        var normalizedEmail = userManager.NormalizeEmail(email) ?? email.ToUpperInvariant();

        var duplicateEmail = await dbContext.Users
            .AsNoTracking()
            .AnyAsync(
                u => u.Id != actor.UserId &&
                     (u.NormalizedEmail == normalizedEmail || EF.Functions.ILike(u.Email!, email)),
                cancellationToken);

        if (duplicateEmail)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(actor.UserId, "Profile.Update", $"User:{actor.UserId}", "Rejected", "Duplicate email rejected during profile update."),
                cancellationToken);
            return MutationResult<UserProfileDto>.Conflict(
                "duplicate_email",
                "Duplicate email.",
                "Another account already uses this email address.",
                new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    [nameof(request.Email)] = ["Another account already uses this email address."]
                });
        }

        await using var tx = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == actor.UserId, cancellationToken);
        if (user is null)
        {
            return MutationResult<UserProfileDto>.NotFound("User not found.");
        }

        var emailChanged = !string.Equals(user.NormalizedEmail, normalizedEmail, StringComparison.Ordinal);

        user.FullName = fullName;
        user.PhoneNumber = phone;
        user.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;

        if (emailChanged)
        {
            user.Email = email;
            user.NormalizedEmail = normalizedEmail;
            user.UserName = email;
            user.NormalizedUserName = userManager.NormalizeName(email) ?? normalizedEmail;
            user.EmailConfirmed = true;
        }

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "Profile.Update",
            $"User:{actor.UserId}",
            "Success",
            emailChanged
                ? "Updated profile details and synchronized email."
                : "Updated profile details."));

        await dbContext.SaveChangesAsync(cancellationToken);
        await tx.CommitAsync(cancellationToken);

        var updated = await LoadProfileDtoAsync(actor.UserId, actor.Role, cancellationToken);
        return updated is null
            ? MutationResult<UserProfileDto>.NotFound("User not found.")
            : MutationResult<UserProfileDto>.Ok(updated);
    }

    public async Task<MutationResult<ChangePasswordResponse>> ChangePasswordAsync(
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = currentUserService.GetRequiredUser();

        if (!string.IsNullOrEmpty(request.ConfirmPassword) &&
            !string.Equals(request.NewPassword, request.ConfirmPassword, StringComparison.Ordinal))
        {
            return MutationResult<ChangePasswordResponse>.ValidationError(
                nameof(request.ConfirmPassword),
                "New password and confirmation do not match.");
        }

        if (string.Equals(request.CurrentPassword, request.NewPassword, StringComparison.Ordinal))
        {
            return MutationResult<ChangePasswordResponse>.ValidationError(
                nameof(request.NewPassword),
                "New password must be different from the current password.");
        }

        var user = await userManager.FindByIdAsync(actor.UserId.ToString(CultureInfo.InvariantCulture));
        if (user is null)
        {
            return MutationResult<ChangePasswordResponse>.NotFound("User not found.");
        }

        var changeResult = await userManager.ChangePasswordAsync(user, request.CurrentPassword, request.NewPassword);
        if (!changeResult.Succeeded)
        {
            if (changeResult.Errors.Any(e => string.Equals(e.Code, "PasswordMismatch", StringComparison.Ordinal)))
            {
                await auditWriter.WriteIndependentAsync(
                    new AuditEntry(actor.UserId, "Profile.ChangePassword", $"User:{actor.UserId}", "Rejected", "Current password verification failed."),
                    cancellationToken);

                return MutationResult<ChangePasswordResponse>.ValidationError(
                    nameof(request.CurrentPassword),
                    "Current password is incorrect.",
                    "invalid_current_password",
                    "Current password verification failed.");
            }

            await auditWriter.WriteIndependentAsync(
                new AuditEntry(actor.UserId, "Profile.ChangePassword", $"User:{actor.UserId}", "Rejected", "Password change rejected by password policy."),
                cancellationToken);

            return MapIdentityValidationFailure<ChangePasswordResponse>(
                nameof(request.NewPassword),
                changeResult,
                "password_policy_violation");
        }

        user.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "Profile.ChangePassword",
            $"User:{actor.UserId}",
            "Success",
            "Password changed and security stamp rotated."));

        await dbContext.SaveChangesAsync(cancellationToken);

        var zoneName = user.ZoneId.HasValue
            ? await dbContext.Zones.AsNoTracking()
                .Where(z => z.ZoneId == user.ZoneId.Value)
                .Select(z => z.ZoneName)
                .FirstOrDefaultAsync(cancellationToken)
            : null;

        var effectivePermissions = rolePermissionEvaluator is not null
            ? await rolePermissionEvaluator.GetEffectivePermissionsAsync(actor.Role, cancellationToken)
            : null;

        var token = jwtTokenService.GenerateAccessToken(user, actor.Role);
        var authUser = new AuthUserDto(
            user.Id,
            user.FullName,
            user.Email ?? string.Empty,
            actor.Role,
            user.ZoneId,
            zoneName,
            user.Status,
            EffectivePermissions: effectivePermissions);

        return MutationResult<ChangePasswordResponse>.Ok(new ChangePasswordResponse(
            "Password changed successfully. Previous tokens have been invalidated.",
            token.AccessToken,
            "Bearer",
            token.ExpiresAtUtc,
            token.ExpiresInSeconds,
            authUser));
    }

    private async Task<UserProfileDto?> LoadProfileDtoAsync(
        int userId,
        string role,
        CancellationToken cancellationToken)
    {
        var profile = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new UserProfileDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                role,
                u.ZoneId,
                u.Zone != null ? u.Zone.ZoneName : null,
                u.Status,
                u.CreatedAt,
                u.UpdatedAt))
            .FirstOrDefaultAsync(cancellationToken);

        if (profile is null || rolePermissionEvaluator is null)
        {
            return profile;
        }

        var effectivePermissions = await rolePermissionEvaluator.GetEffectivePermissionsAsync(role, cancellationToken);
        return profile with { EffectivePermissions = effectivePermissions };
    }

    private static MutationResult<T> MapIdentityValidationFailure<T>(
        string field,
        IdentityResult result,
        string errorCode)
    {
        var messages = result.Errors
            .Select(e => e.Description)
            .Where(d => !string.IsNullOrWhiteSpace(d))
            .Distinct(StringComparer.Ordinal)
            .ToArray();

        if (messages.Length == 0)
        {
            messages = ["The operation failed validation."];
        }

        return MutationResult<T>.ValidationErrors(
            new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
            {
                [field] = messages
            },
            errorCode);
    }
}
