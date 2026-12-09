using System.Globalization;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Identity;

public sealed class AuthService(
    UserManager<User> userManager,
    MdmsDbContext dbContext,
    IJwtTokenService jwtTokenService,
    IAuditWriter auditWriter,
    IEmailService emailService,
    IOptions<FrontendUrlOptions> frontendUrlOptionsAccessor,
    TimeProvider timeProvider,
    ILogger<AuthService> logger,
    IRolePermissionEvaluator? rolePermissionEvaluator = null) : IAuthService
{
    public async Task<AuthResult<LoginResponse>> LoginAsync(
        LoginRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        var normalizedInputEmail = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(normalizedInputEmail);
        if (user is null)
        {
            logger.LogWarning("Login failed: account not found.");
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(null, "Auth.Login", "AuthSession", "Rejected", "Login failed: invalid credentials."),
                cancellationToken);
            return InvalidCredentials();
        }

        if (userManager.SupportsUserLockout && await userManager.IsLockedOutAsync(user))
        {
            logger.LogWarning("Login rejected for locked user {UserId}.", user.Id);
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.Login", $"User:{user.Id}", "Rejected", "Login rejected: account locked."),
                cancellationToken);
            return AuthResult<LoginResponse>.Fail(
                StatusCodes.Status423Locked,
                "account_locked",
                "Account locked.",
                "This account is temporarily locked due to multiple failed login attempts. Please try again later.");
        }

        if (!await userManager.HasPasswordAsync(user))
        {
            logger.LogWarning("Login rejected for user {UserId}: password setup incomplete.", user.Id);
            return AuthResult<LoginResponse>.Fail(
                StatusCodes.Status403Forbidden,
                "password_setup_required",
                "Password setup required.",
                "Account password setup has not been completed. Please complete your account setup or contact your administrator.");
        }

        var passwordValid = await userManager.CheckPasswordAsync(user, request.Password);
        if (!passwordValid)
        {
            if (userManager.SupportsUserLockout && await userManager.GetLockoutEnabledAsync(user))
            {
                await userManager.AccessFailedAsync(user);
                if (await userManager.IsLockedOutAsync(user))
                {
                    logger.LogWarning("User {UserId} locked out after repeated failed login attempts.", user.Id);
                    return AuthResult<LoginResponse>.Fail(
                        StatusCodes.Status423Locked,
                        "account_locked",
                        "Account locked.",
                        "This account has been temporarily locked due to multiple failed login attempts. Please try again later.");
                }
            }

            logger.LogWarning("Login failed for user {UserId}: invalid credentials.", user.Id);
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.Login", $"User:{user.Id}", "Rejected", "Login failed: invalid credentials."),
                cancellationToken);
            return InvalidCredentials();
        }

        if (userManager.SupportsUserLockout && await userManager.GetAccessFailedCountAsync(user) > 0)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        if (!string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Login rejected for user {UserId}: account status is {Status}.", user.Id, user.Status);
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.Login", $"User:{user.Id}", "Rejected", $"Login rejected: status {user.Status}."),
                cancellationToken);
            return AuthResult<LoginResponse>.Fail(
                StatusCodes.Status403Forbidden,
                "account_inactive",
                "Account inactive.",
                "Your account is not active. Please contact your administrator.");
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1 || !MdmsRoles.IsValid(roles[0]))
        {
            logger.LogWarning("Login rejected for user {UserId}: invalid role assignment (count={RoleCount}).", user.Id, roles.Count);
            return AuthResult<LoginResponse>.Fail(
                StatusCodes.Status403Forbidden,
                "invalid_role_assignment",
                "Account configuration invalid.",
                "Your account does not have a valid role assignment. Please contact your administrator.");
        }

        var role = roles[0];
        user.LastActivityAtUtc = timeProvider.GetUtcNow().UtcDateTime;
        await dbContext.SaveChangesAsync(cancellationToken);

        var authUser = await BuildAuthUserDtoAsync(user, role, cancellationToken);
        var token = jwtTokenService.GenerateAccessToken(user, role);

        await auditWriter.WriteIndependentAsync(
            new AuditEntry(user.Id, "Auth.Login", $"User:{user.Id}", "Success", $"Authenticated with role {role}."),
            cancellationToken);
        logger.LogInformation("User {UserId} authenticated with role {Role}.", user.Id, role);

        return AuthResult<LoginResponse>.Ok(new LoginResponse(
            AccessToken: token.AccessToken,
            TokenType: "Bearer",
            ExpiresAtUtc: token.ExpiresAtUtc,
            ExpiresInSeconds: token.ExpiresInSeconds,
            User: authUser));
    }

    public async Task<AuthResult<AuthUserDto>> GetCurrentSessionAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (userId <= 0)
        {
            return AuthResult<AuthUserDto>.Fail(
                StatusCodes.Status401Unauthorized,
                "invalid_token",
                "Authentication required.",
                "The authentication token does not contain a valid user identifier.");
        }

        var user = await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
        if (user is null)
        {
            logger.LogWarning("Session check rejected: user {UserId} no longer exists.", userId);
            return AuthResult<AuthUserDto>.Fail(
                StatusCodes.Status401Unauthorized,
                "account_not_found",
                "Session invalid.",
                "The authenticated user account no longer exists.");
        }

        if (!string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Session check rejected for user {UserId}: account status is {Status}.", user.Id, user.Status);
            return AuthResult<AuthUserDto>.Fail(
                StatusCodes.Status401Unauthorized,
                "account_inactive",
                "Account inactive.",
                "Your account is not active.");
        }

        var roles = await userManager.GetRolesAsync(user);
        if (roles.Count != 1 || !MdmsRoles.IsValid(roles[0]))
        {
            logger.LogWarning("Session check rejected for user {UserId}: invalid role assignment (count={RoleCount}).", user.Id, roles.Count);
            return AuthResult<AuthUserDto>.Fail(
                StatusCodes.Status403Forbidden,
                "invalid_role_assignment",
                "Account configuration invalid.",
                "Your account does not have a valid role assignment. Please contact your administrator.");
        }

        var authUser = await BuildAuthUserDtoAsync(user, roles[0], cancellationToken);
        return AuthResult<AuthUserDto>.Ok(authUser);
    }

    public async Task<AuthResult<SessionActivityResponse>> RecordActivityAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        if (userId <= 0)
        {
            return AuthResult<SessionActivityResponse>.Fail(
                StatusCodes.Status401Unauthorized,
                "invalid_token",
                "Authentication required.",
                "The authentication token does not contain a valid user identifier.");
        }

        var user = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        if (user is null)
        {
            return AuthResult<SessionActivityResponse>.Fail(
                StatusCodes.Status401Unauthorized,
                "account_not_found",
                "Session invalid.",
                "The authenticated user account no longer exists.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        user.LastActivityAtUtc = nowUtc;
        await dbContext.SaveChangesAsync(cancellationToken);

        var autoLogoutMinutes = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => e.AutoLogoutTimer)
            .FirstOrDefaultAsync(cancellationToken);

        return AuthResult<SessionActivityResponse>.Ok(new SessionActivityResponse(nowUtc, autoLogoutMinutes));
    }

    public async Task<AuthResult<ClientConfigurationDto>> GetClientConfigurationAsync(
        CancellationToken cancellationToken = default)
    {
        var settings = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => new ClientConfigurationDto(
                e.AutoLogoutTimer ?? 15,
                e.TimeZone ?? "Asia/Kolkata",
                e.Currency ?? "INR",
                e.DateFormat ?? "dd/MM/yyyy",
                e.DefaultLanguage ?? "English"))
            .FirstOrDefaultAsync(cancellationToken);

        return AuthResult<ClientConfigurationDto>.Ok(settings ?? new ClientConfigurationDto(
            15, "Asia/Kolkata", "INR", "dd/MM/yyyy", "English"));
    }

    public async Task<AuthResult<ForgotPasswordResponse>> ForgotPasswordAsync(
        ForgotPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        const string genericMessage =
            "If an eligible account with that email address exists, a password reset link has been sent.";

        var email = request.Email.Trim();
        var user = await userManager.FindByEmailAsync(email);
        if (user is null)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(null, "Auth.ForgotPassword", "AuthSession", "Ignored", "Reset requested for unknown email."),
                cancellationToken);
            return AuthResult<ForgotPasswordResponse>.Ok(new ForgotPasswordResponse(genericMessage));
        }

        if (!string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase) ||
            !await userManager.HasPasswordAsync(user))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.ForgotPassword", $"User:{user.Id}", "Ignored", $"Reset skipped for status {user.Status}."),
                cancellationToken);
            return AuthResult<ForgotPasswordResponse>.Ok(new ForgotPasswordResponse(genericMessage));
        }

        var rawToken = await userManager.GeneratePasswordResetTokenAsync(user);
        var encodedToken = AccountTokenCodec.Encode(user.Id, rawToken);
        var resetUrl = frontendUrlOptionsAccessor.Value.ResolveActionLink(
            request.ClientApp,
            encodedToken,
            isAccountSetup: false);

        var emailResult = await emailService.SendPasswordResetEmailAsync(
            user.Email!,
            user.FullName,
            resetUrl,
            cancellationToken);

        await auditWriter.WriteIndependentAsync(
            new AuditEntry(
                user.Id,
                "Auth.ForgotPassword",
                $"User:{user.Id}",
                emailResult.Succeeded ? "Success" : "Failed",
                $"Password reset email dispatch status: {emailResult.DeliveryStatus}."),
            cancellationToken);

        return AuthResult<ForgotPasswordResponse>.Ok(new ForgotPasswordResponse(genericMessage));
    }

    public async Task<AuthResult<PasswordActionResponse>> ResetPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!AccountTokenCodec.TryDecode(request.Token, out var userId, out var rawToken))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(null, "Auth.ResetPassword", "AuthSession", "Rejected", "Invalid reset token format."),
                cancellationToken);
            return InvalidOrExpiredToken();
        }

        var user = await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
        if (user is null || !string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user?.Id, "Auth.ResetPassword", $"User:{userId}", "Rejected", "Reset rejected: account missing or inactive."),
                cancellationToken);
            return InvalidOrExpiredToken();
        }

        if (!await userManager.HasPasswordAsync(user))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.ResetPassword", $"User:{user.Id}", "Rejected", "Reset rejected: account has not completed initial setup."),
                cancellationToken);
            return InvalidOrExpiredToken();
        }

        var resetResult = await userManager.ResetPasswordAsync(user, rawToken, request.NewPassword);
        if (!resetResult.Succeeded)
        {
            var isTokenFailure = resetResult.Errors.Any(e =>
                e.Code.Contains("Token", StringComparison.OrdinalIgnoreCase));

            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    user.Id,
                    "Auth.ResetPassword",
                    $"User:{user.Id}",
                    "Rejected",
                    isTokenFailure ? "Reset rejected: invalid or expired token." : "Reset rejected: password policy validation failed."),
                cancellationToken);

            return isTokenFailure
                ? InvalidOrExpiredToken()
                : PasswordPolicyFailure(resetResult);
        }

        if (userManager.SupportsUserLockout && await userManager.IsLockedOutAsync(user))
        {
            await userManager.SetLockoutEndDateAsync(user, null);
        }

        user.UpdatedAt = timeProvider.GetUtcNow().UtcDateTime;
        await userManager.UpdateAsync(user);

        await auditWriter.WriteIndependentAsync(
            new AuditEntry(user.Id, "Auth.ResetPassword", $"User:{user.Id}", "Success", "Password reset completed."),
            cancellationToken);

        return AuthResult<PasswordActionResponse>.Ok(new PasswordActionResponse(
            "Your password has been updated. You can now sign in with your new password."));
    }

    public async Task<AuthResult<PasswordActionResponse>> SetupPasswordAsync(
        ResetPasswordRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();

        if (!AccountTokenCodec.TryDecode(request.Token, out var userId, out var rawToken))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(null, "Auth.SetupPassword", "AuthSession", "Rejected", "Invalid setup token format."),
                cancellationToken);
            return InvalidOrExpiredToken();
        }

        var user = await userManager.FindByIdAsync(userId.ToString(CultureInfo.InvariantCulture));
        if (user is null || string.Equals(user.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user?.Id, "Auth.SetupPassword", $"User:{userId}", "Rejected", "Setup rejected: account missing or deactivated."),
                cancellationToken);
            return InvalidOrExpiredToken();
        }

        if (!string.Equals(user.Status, "Pending", StringComparison.OrdinalIgnoreCase) ||
            await userManager.HasPasswordAsync(user))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.SetupPassword", $"User:{user.Id}", "Rejected", "Setup rejected: account setup already completed."),
                cancellationToken);
            return InvalidOrExpiredToken();
        }

        var tokenValid = await userManager.VerifyUserTokenAsync(
            user,
            TokenOptions.DefaultProvider,
            AccountProvisioningService.AccountSetupTokenPurpose,
            rawToken);

        if (!tokenValid)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.SetupPassword", $"User:{user.Id}", "Rejected", "Setup rejected: invalid or expired setup token."),
                cancellationToken);
            return InvalidOrExpiredToken();
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var addPasswordResult = await userManager.AddPasswordAsync(user, request.NewPassword);
        if (!addPasswordResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(user.Id, "Auth.SetupPassword", $"User:{user.Id}", "Rejected", "Setup rejected: password policy validation failed."),
                cancellationToken);
            return PasswordPolicyFailure(addPasswordResult);
        }

        // Rotate SecurityStamp so the setup token cannot be replayed.
        var stampResult = await userManager.UpdateSecurityStampAsync(user);
        if (!stampResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return PasswordPolicyFailure(stampResult);
        }

        user.Status = "Active";
        user.EmailConfirmed = true;
        user.UpdatedAt = utcNow;
        var updateResult = await userManager.UpdateAsync(user);
        if (!updateResult.Succeeded)
        {
            await transaction.RollbackAsync(cancellationToken);
            return PasswordPolicyFailure(updateResult);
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
            Status = "Active",
            EffectiveFrom = utcNow,
            Notes = "Initial password setup completed.",
            ChangedByUserId = user.Id
        });

        auditWriter.Add(new AuditEntry(
            user.Id,
            "Auth.SetupPassword",
            $"User:{user.Id}",
            "Success",
            "Account setup completed and account activated."));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return AuthResult<PasswordActionResponse>.Ok(new PasswordActionResponse(
            "Your account setup is complete. You can now sign in with your new password."));
    }

    private async Task<AuthUserDto> BuildAuthUserDtoAsync(
        User user,
        string role,
        CancellationToken cancellationToken)
    {
        string? zoneName = null;
        if (user.ZoneId.HasValue)
        {
            zoneName = await dbContext.Zones
                .AsNoTracking()
                .Where(z => z.ZoneId == user.ZoneId.Value)
                .Select(z => z.ZoneName)
                .FirstOrDefaultAsync(cancellationToken);
        }

        var enterpriseSetting = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => new { e.AutoLogoutTimer, e.DefaultLanguage })
            .FirstOrDefaultAsync(cancellationToken);

        var userPref = await dbContext.UserNotificationPreferences
            .AsNoTracking()
            .Where(p => p.UserId == user.Id)
            .Select(p => new { p.PreferredTheme, p.PreferredLanguage })
            .FirstOrDefaultAsync(cancellationToken);

        var effectiveLanguage = userPref?.PreferredLanguage
            ?? NormalizeEnterpriseLanguageCode(enterpriseSetting?.DefaultLanguage);

        var effectivePermissions = rolePermissionEvaluator is not null
            ? await rolePermissionEvaluator.GetEffectivePermissionsAsync(role, cancellationToken)
            : null;

        return new AuthUserDto(
            UserId: user.Id,
            FullName: user.FullName,
            Email: user.Email ?? string.Empty,
            Role: role,
            ZoneId: user.ZoneId,
            ZoneName: zoneName,
            Status: user.Status,
            AutoLogoutMinutes: enterpriseSetting?.AutoLogoutTimer,
            PreferredTheme: userPref?.PreferredTheme,
            PreferredLanguage: effectiveLanguage,
            EffectivePermissions: effectivePermissions);
    }

    internal static string NormalizeEnterpriseLanguageCode(string? language)
    {
        var trimmed = language?.Trim();
        if (string.Equals(trimmed, "KN", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Kannada", StringComparison.OrdinalIgnoreCase))
        {
            return "KN";
        }

        if (string.Equals(trimmed, "HI", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Hindi", StringComparison.OrdinalIgnoreCase))
        {
            return "HI";
        }

        return "EN";
    }

    private static AuthResult<LoginResponse> InvalidCredentials() =>
        AuthResult<LoginResponse>.Fail(
            StatusCodes.Status401Unauthorized,
            "invalid_credentials",
            "Authentication failed.",
            "Invalid email or password.");

    private static AuthResult<PasswordActionResponse> InvalidOrExpiredToken() =>
        AuthResult<PasswordActionResponse>.Fail(
            StatusCodes.Status400BadRequest,
            "invalid_or_expired_token",
            "Invalid or expired link.",
            "This link is invalid, expired, or has already been used.");

    private static AuthResult<PasswordActionResponse> PasswordPolicyFailure(IdentityResult result)
    {
        var detail = result.Errors.FirstOrDefault()?.Description
            ?? "The password does not meet the security requirements.";
        return AuthResult<PasswordActionResponse>.Fail(
            StatusCodes.Status400BadRequest,
            "password_policy_failed",
            "Password validation failed.",
            detail);
    }
}
