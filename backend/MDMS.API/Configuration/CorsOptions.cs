namespace MDMS.API.Configuration;

public sealed class CorsOptions
{
    public const string SectionName = "Cors";

    public string[] AllowedOrigins { get; set; } = [];

    public static bool TryValidate(
        CorsOptions options,
        bool isDevelopment,
        out string errorMessage)
    {
        if (options.AllowedOrigins.Length == 0)
        {
            errorMessage = isDevelopment
                ? "Cors:AllowedOrigins must contain at least one origin."
                : "Cors:AllowedOrigins must be explicitly configured outside Development.";
            return false;
        }

        foreach (var origin in options.AllowedOrigins)
        {
            if (string.IsNullOrWhiteSpace(origin) || origin == "*")
            {
                errorMessage = "Cors:AllowedOrigins cannot contain empty or wildcard ('*') origins.";
                return false;
            }

            if (!Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
                (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                errorMessage = $"Cors:AllowedOrigins contains an invalid origin URI: '{origin}'.";
                return false;
            }
        }

        errorMessage = string.Empty;
        return true;
    }
}
