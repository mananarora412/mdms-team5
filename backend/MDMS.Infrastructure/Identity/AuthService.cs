using System.Globalization;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Identity;

public sealed class AuthService(
    UserManager<User> userManager,
    MdmsDbContext dbContext,
    IJwtTokenService jwtTokenService,
    ILogger<AuthService> logger) : IAuthService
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
            return InvalidCredentials();
        }

        if (userManager.SupportsUserLockout && await userManager.IsLockedOutAsync(user))
        {
            logger.LogWarning("Login rejected for locked user {UserId}.", user.Id);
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
            return InvalidCredentials();
        }

        if (userManager.SupportsUserLockout && await userManager.GetAccessFailedCountAsync(user) > 0)
        {
            await userManager.ResetAccessFailedCountAsync(user);
        }

        if (!string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning("Login rejected for user {UserId}: account status is {Status}.", user.Id, user.Status);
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
        var authUser = await BuildAuthUserDtoAsync(user, role, cancellationToken);
        var token = jwtTokenService.GenerateAccessToken(user, role);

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

        return new AuthUserDto(
            UserId: user.Id,
            FullName: user.FullName,
            Email: user.Email ?? string.Empty,
            Role: role,
            ZoneId: user.ZoneId,
            ZoneName: zoneName,
            Status: user.Status);
    }

    private static AuthResult<LoginResponse> InvalidCredentials() =>
        AuthResult<LoginResponse>.Fail(
            StatusCodes.Status401Unauthorized,
            "invalid_credentials",
            "Authentication failed.",
            "Invalid email or password.");
}
