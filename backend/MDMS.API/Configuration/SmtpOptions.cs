namespace MDMS.API.Configuration;

/// <summary>
/// Configuration options for Phase 2 SMTP email delivery (mandatory starting in M08).
/// </summary>
public sealed class SmtpOptions
{
    public const string SectionName = "Smtp";

    public string Host { get; set; } = string.Empty;
    public int Port { get; set; } = 587;
    public string SenderEmail { get; set; } = string.Empty;
    public string SenderName { get; set; } = "MDMS";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool UseSsl { get; set; } = true;

    /// <summary>
    /// Validates baseline numeric/format bounds without requiring SMTP credentials before M08.
    /// </summary>
    public static bool TryValidateBaseline(SmtpOptions options, out string errorMessage)
    {
        if (options.Port is < 1 or > 65535)
        {
            errorMessage = "Smtp:Port must be between 1 and 65535.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }

    /// <summary>
    /// Strict validation intended for M08+ when email delivery becomes mandatory.
    /// </summary>
    public static bool TryValidateRequired(SmtpOptions options, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(options.Host) ||
            string.IsNullOrWhiteSpace(options.SenderEmail))
        {
            errorMessage = "Smtp:Host and Smtp:SenderEmail must be configured.";
            return false;
        }

        return TryValidateBaseline(options, out errorMessage);
    }
}
