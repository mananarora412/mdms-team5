using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

public sealed record LoginRequest(
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Email must be a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    string Email,
    [Required(ErrorMessage = "Password is required.")]
    string Password);

public sealed record AuthUserDto(
    int UserId,
    string FullName,
    string Email,
    string Role,
    int? ZoneId,
    string? ZoneName,
    string Status,
    int? AutoLogoutMinutes = null,
    string? PreferredTheme = null,
    string? PreferredLanguage = null,
    IReadOnlyDictionary<string, bool>? EffectivePermissions = null);

public sealed record SessionActivityResponse(
    DateTime LastActivityAtUtc,
    int? AutoLogoutMinutes);

/// <summary>Safe enterprise-wide display and inactivity configuration for authenticated clients.</summary>
public sealed record ClientConfigurationDto(
    int AutoLogoutMinutes,
    string TimeZone,
    string Currency,
    string DateFormat,
    string DefaultLanguage);

public sealed record LoginResponse(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc,
    int ExpiresInSeconds,
    AuthUserDto User);

public sealed record LogoutResponse(
    string Message);

public sealed record ForgotPasswordRequest(
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Email must be a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    string Email,
    [StringLength(20, ErrorMessage = "ClientApp cannot exceed 20 characters.")]
    string? ClientApp = null);

public sealed record ForgotPasswordResponse(
    string Message);

public sealed record ResetPasswordRequest(
    [Required(ErrorMessage = "Token is required.")]
    string Token,
    [Required(ErrorMessage = "New password is required.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "Password must be at least 8 characters long.")]
    string NewPassword);

public sealed record PasswordActionResponse(
    string Message);

public sealed record AuthError(
    int StatusCode,
    string ErrorCode,
    string Title,
    string Detail);

public sealed record AuthResult<T>(
    bool Succeeded,
    T? Value,
    AuthError? Error)
{
    public static AuthResult<T> Ok(T value) => new(true, value, null);

    public static AuthResult<T> Fail(int statusCode, string errorCode, string title, string detail) =>
        new(false, default, new AuthError(statusCode, errorCode, title, detail));
}
