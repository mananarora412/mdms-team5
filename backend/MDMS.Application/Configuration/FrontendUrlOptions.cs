namespace MDMS.Application.Configuration;

public sealed class FrontendUrlOptions
{
    public const string SectionName = "FrontendUrls";

    public string ReactBaseUrl { get; set; } = "http://localhost:5173";
    public string RazorBaseUrl { get; set; } = "https://localhost:7180";
    public string DefaultClient { get; set; } = "React";

    public string ResolveActionLink(string? clientApp, string encodedToken, bool isAccountSetup)
    {
        var useRazor = string.Equals(clientApp?.Trim(), "razor", StringComparison.OrdinalIgnoreCase)
            || (string.IsNullOrWhiteSpace(clientApp)
                && string.Equals(DefaultClient?.Trim(), "razor", StringComparison.OrdinalIgnoreCase));

        var baseUrl = (useRazor ? RazorBaseUrl : ReactBaseUrl).TrimEnd('/');
        var escapedToken = Uri.EscapeDataString(encodedToken);
        return isAccountSetup
            ? $"{baseUrl}/reset-password/{escapedToken}?mode=setup"
            : $"{baseUrl}/reset-password/{escapedToken}";
    }
}
