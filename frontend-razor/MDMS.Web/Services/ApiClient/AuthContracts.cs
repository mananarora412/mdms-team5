namespace MDMS.Web.Services.ApiClient;

public sealed record LoginApiRequest(
    string Email,
    string Password);

public sealed record AuthUserApiResponse(
    int UserId,
    string FullName,
    string Email,
    string Role,
    int? ZoneId,
    string? ZoneName,
    string Status);

public sealed record LoginApiResponse(
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc,
    int ExpiresInSeconds,
    AuthUserApiResponse User);

public sealed record LogoutApiResponse(
    string Message);

public sealed record ForgotPasswordApiRequest(
    string Email,
    string? ClientApp = "razor");

public sealed record ForgotPasswordApiResponse(
    string Message);

public sealed record ResetPasswordApiRequest(
    string Token,
    string NewPassword);

public sealed record PasswordActionApiResponse(
    string Message);
