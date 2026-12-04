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
    string Status);

public sealed record LoginResponse(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc,
    int ExpiresInSeconds,
    AuthUserDto User);

public sealed record LogoutResponse(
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
