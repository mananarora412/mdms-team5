using System.Globalization;
using System.Text;
using Microsoft.AspNetCore.WebUtilities;

namespace MDMS.Infrastructure.Identity;

internal static class AccountTokenCodec
{
    public static string Encode(int userId, string rawToken)
    {
        var payload = $"{userId.ToString(CultureInfo.InvariantCulture)}:{rawToken}";
        return WebEncoders.Base64UrlEncode(Encoding.UTF8.GetBytes(payload));
    }

    public static bool TryDecode(string? encodedToken, out int userId, out string rawToken)
    {
        userId = 0;
        rawToken = string.Empty;

        if (string.IsNullOrWhiteSpace(encodedToken))
        {
            return false;
        }

        try
        {
            var bytes = WebEncoders.Base64UrlDecode(encodedToken.Trim());
            var payload = Encoding.UTF8.GetString(bytes);
            var separatorIndex = payload.IndexOf(':');
            if (separatorIndex <= 0 || separatorIndex == payload.Length - 1)
            {
                return false;
            }

            if (!int.TryParse(payload[..separatorIndex], NumberStyles.Integer, CultureInfo.InvariantCulture, out userId) ||
                userId <= 0)
            {
                return false;
            }

            rawToken = payload[(separatorIndex + 1)..];
            return !string.IsNullOrWhiteSpace(rawToken);
        }
        catch (FormatException)
        {
            return false;
        }
    }
}
