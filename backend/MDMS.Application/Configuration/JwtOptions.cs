namespace MDMS.Application.Configuration;

/// <summary>
/// Configuration options for Phase 2 JWT Bearer authentication (mandatory starting in M03).
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinimumSigningKeyLength = 32;

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string SigningKey { get; set; } = string.Empty;
    public int AccessTokenLifetimeMinutes { get; set; } = 60;

    /// <summary>
    /// Validates partial configuration in M01-B (if a SigningKey is supplied, it must meet minimum length
    /// and lifetime must be positive). Full mandatory validation is enforced when JWT auth activates in M03.
    /// </summary>
    public static bool TryValidateBaseline(JwtOptions options, out string errorMessage)
    {
        if (options.AccessTokenLifetimeMinutes <= 0)
        {
            errorMessage = "Jwt:AccessTokenLifetimeMinutes must be a positive integer.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(options.SigningKey) &&
            options.SigningKey.Trim().Length < MinimumSigningKeyLength)
        {
            errorMessage = $"Jwt:SigningKey must be at least {MinimumSigningKeyLength} characters when configured.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    /// <summary>
    /// Strict validation enforced in M03+ when JWT issuance and validation are active.
    /// </summary>
    public static bool TryValidateRequired(JwtOptions options, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(options.Issuer) ||
            string.IsNullOrWhiteSpace(options.Audience) ||
            string.IsNullOrWhiteSpace(options.SigningKey))
        {
            errorMessage = "Jwt:Issuer, Jwt:Audience, and Jwt:SigningKey must all be configured.";
            return false;
        }

        return TryValidateBaseline(options, out errorMessage);
    }
}
