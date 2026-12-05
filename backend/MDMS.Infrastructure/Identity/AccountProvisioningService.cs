using System.Globalization;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Identity;

public sealed class AccountProvisioningService(
    UserManager<User> userManager,
    SingleRoleAssignmentService singleRoleAssignmentService,
    MdmsDbContext dbContext,
    IEmailService emailService,
    IAuditWriter auditWriter,
    IOptions<FrontendUrlOptions> frontendUrlOptionsAccessor,
    TimeProvider timeProvider) : IAccountProvisioningService
{
    public const string AccountSetupTokenPurpose = "AccountSetup";

    public async Task<MutationResult<ProvisionedUserResult>> ProvisionUserAsync(
        ProvisionUserCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedRole = MdmsRoles.Normalize(command.Role);
        if (normalizedRole is null)
        {
            return MutationResult<ProvisionedUserResult>.ValidationError(
                nameof(command.Role),
                $"Role must be one of: {string.Join(", ", MdmsRoles.All)}.");
        }

        var email = command.Email.Trim();
        var fullName = command.FullName.Trim();
        var phone = string.IsNullOrWhiteSpace(command.Phone) ? null : command.Phone.Trim();

        if (normalizedRole == MdmsRoles.EnterpriseAdmin && command.ZoneId.HasValue)
        {
            return MutationResult<ProvisionedUserResult>.ValidationError(
                nameof(command.ZoneId),
                "Enterprise administrators cannot be assigned to a specific zone.");
        }

        if (normalizedRole != MdmsRoles.EnterpriseAdmin && !command.ZoneId.HasValue)
        {
            return MutationResult<ProvisionedUserResult>.ValidationError(
                nameof(command.ZoneId),
                $"{normalizedRole} accounts must be assigned to a zone.");
        }

        if (command.ZoneId.HasValue)
        {
            var zone = await dbContext.Zones
                .AsNoTracking()
                .Where(z => z.ZoneId == command.ZoneId.Value)
                .Select(z => new { z.ZoneId, z.Status })
                .FirstOrDefaultAsync(cancellationToken);

            if (zone is null)
            {
                return MutationResult<ProvisionedUserResult>.NotFound("Zone not found.");
            }

            if (!string.Equals(zone.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return MutationResult<ProvisionedUserResult>.Conflict(
                    "zone_inactive",
                    "Zone inactive.",
                    "Cannot provision an account in a deactivated zone.");
            }
        }

        var existingByEmail = await userManager.FindByEmailAsync(email);
        if (existingByEmail is not null)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    command.ActorUserId,
                    "User.Provision",
                    $"UserEmail:{email}",
                    "Rejected",
                    "Provisioning rejected: duplicate email."),
                cancellationToken);

            return MutationResult<ProvisionedUserResult>.Conflict(
                "duplicate_email",
                "Duplicate email.",
                "An account with this email address already exists.",
                new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    ["Email"] = ["An account with this email address already exists."]
                });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var user = new User
        {
            FullName = fullName,
            Email = email,
            UserName = email,
            PhoneNumber = phone,
            ZoneId = command.ZoneId,
            Status = "Pending",
            EmailConfirmed = false,
            CreatedAt = utcNow,
            UpdatedAt = utcNow
        };

        var ownsTransaction = dbContext.Database.CurrentTransaction is null;
        await using var transaction = ownsTransaction
            ? await dbContext.Database.BeginTransactionAsync(cancellationToken)
            : null;

        var createResult = await userManager.CreateAsync(user);
        if (!createResult.Succeeded)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return MapIdentityFailure(createResult);
        }

        var roleResult = await singleRoleAssignmentService.SetSingleRoleAsync(user, normalizedRole, cancellationToken);
        if (!roleResult.Succeeded)
        {
            if (transaction is not null)
            {
                await transaction.RollbackAsync(cancellationToken);
            }

            return MapIdentityFailure(roleResult);
        }

        dbContext.UserStatusHistories.Add(new UserStatusHistory
        {
            UserId = user.Id,
            Status = "Pending",
            EffectiveFrom = utcNow,
            Notes = "Account provisioned; awaiting password setup.",
            ChangedByUserId = command.ActorUserId
        });

        dbContext.UserNotificationPreferences.Add(new UserNotificationPreference
        {
            UserId = user.Id,
            EmailNotifications = true,
            Smsnotifications = false,
            UpdatedAt = utcNow
        });

        auditWriter.Add(new AuditEntry(
            command.ActorUserId,
            "User.Provision",
            $"User:{user.Id}",
            "Success",
            $"Provisioned {normalizedRole} in zone {(command.ZoneId?.ToString(CultureInfo.InvariantCulture) ?? "None")}."));

        await dbContext.SaveChangesAsync(cancellationToken);

        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        string emailDeliveryStatus;
        string? emailDeliveryMessage;
        if (command.DeferSetupEmail)
        {
            emailDeliveryStatus = "Deferred";
            emailDeliveryMessage = null;
        }
        else
        {
            var emailResult = await DispatchSetupEmailAsync(user, command.ClientApp, cancellationToken);
            if (!emailResult.Succeeded)
            {
                await auditWriter.WriteIndependentAsync(
                    new AuditEntry(
                        command.ActorUserId,
                        "User.SetupEmail",
                        $"User:{user.Id}",
                        "Failed",
                        "Account created in Pending state, but setup email delivery failed."),
                    cancellationToken);
            }
            emailDeliveryStatus = emailResult.DeliveryStatus;
            emailDeliveryMessage = emailResult.ErrorMessage;
        }

        var dto = new UserDto(
            user.Id,
            user.FullName,
            user.Email!,
            user.PhoneNumber,
            normalizedRole,
            user.Status,
            user.ZoneId,
            user.CreatedAt);

        return MutationResult<ProvisionedUserResult>.Ok(new ProvisionedUserResult(
            dto,
            emailDeliveryStatus,
            emailDeliveryMessage));
    }

    public async Task<MutationResult<ProvisionedUserResult>> ResendSetupLinkAsync(
        int targetUserId,
        int actorUserId,
        string? clientApp = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var user = await userManager.FindByIdAsync(targetUserId.ToString(CultureInfo.InvariantCulture));
        if (user is null)
        {
            return MutationResult<ProvisionedUserResult>.NotFound("User not found.");
        }

        if (string.Equals(user.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            return MutationResult<ProvisionedUserResult>.Conflict(
                "account_inactive",
                "Account deactivated.",
                "Cannot send a setup link for a deactivated account.");
        }

        if (await userManager.HasPasswordAsync(user) &&
            string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return MutationResult<ProvisionedUserResult>.Conflict(
                "setup_already_completed",
                "Account already active.",
                "This user has already completed password setup. Use password reset instead.");
        }

        var roles = await userManager.GetRolesAsync(user);
        var role = roles.FirstOrDefault() ?? MdmsRoles.Consumer;

        var emailResult = await DispatchSetupEmailAsync(user, clientApp, cancellationToken);
        await auditWriter.WriteIndependentAsync(
            new AuditEntry(
                actorUserId,
                "User.ResendSetup",
                $"User:{user.Id}",
                emailResult.Succeeded ? "Success" : "Failed",
                $"Setup link dispatch status: {emailResult.DeliveryStatus}."),
            cancellationToken);

        var dto = new UserDto(
            user.Id,
            user.FullName,
            user.Email!,
            user.PhoneNumber,
            role,
            user.Status,
            user.ZoneId,
            user.CreatedAt);

        return MutationResult<ProvisionedUserResult>.Ok(new ProvisionedUserResult(
            dto,
            emailResult.DeliveryStatus,
            emailResult.ErrorMessage));
    }

    public async Task<(string DeliveryStatus, string? DeliveryMessage)> DispatchPendingSetupEmailAsync(
        int userId,
        int actorUserId,
        string? clientApp = null,
        CancellationToken cancellationToken = default)
    {
        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return (EmailDeliveryStatuses.Failed, "Provisioned user not found.");
        }

        var emailResult = await DispatchSetupEmailAsync(user, clientApp, cancellationToken);
        if (!emailResult.Succeeded)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    actorUserId,
                    "User.SetupEmail",
                    $"User:{user.Id}",
                    "Failed",
                    "Account created in Pending state, but setup email delivery failed."),
                cancellationToken);
        }

        return (emailResult.DeliveryStatus, emailResult.ErrorMessage);
    }

    private async Task<EmailSendResult> DispatchSetupEmailAsync(
        User user,
        string? clientApp,
        CancellationToken cancellationToken)
    {
        var rawToken = await userManager.GenerateUserTokenAsync(
            user,
            TokenOptions.DefaultProvider,
            AccountSetupTokenPurpose);
        var encodedToken = AccountTokenCodec.Encode(user.Id, rawToken);
        var setupUrl = frontendUrlOptionsAccessor.Value.ResolveActionLink(
            clientApp,
            encodedToken,
            isAccountSetup: true);

        return await emailService.SendAccountSetupEmailAsync(
            user.Email!,
            user.FullName,
            setupUrl,
            cancellationToken);
    }

    private static MutationResult<ProvisionedUserResult> MapIdentityFailure(IdentityResult result)
    {
        var errors = result.Errors
            .GroupBy(e => e.Code.Contains("Email", StringComparison.OrdinalIgnoreCase) ? "Email" : "Identity")
            .ToDictionary(
                g => g.Key,
                g => g.Select(e => e.Description).ToArray(),
                StringComparer.OrdinalIgnoreCase);

        return MutationResult<ProvisionedUserResult>.ValidationErrors(
            errors,
            "identity_validation_failed",
            "User provisioning failed validation.");
    }
}
