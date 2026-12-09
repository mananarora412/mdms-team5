using System.Text;

namespace MDMS.Application.Notifications;

/// <summary>
/// Normalizes and validates Indian mobile phone numbers into international E.164 format (+91XXXXXXXXXX).
/// </summary>
public static class IndianPhoneNumberNormalizer
{
    public const string IndiaCountryCode = "+91";
    private const int LocalMobileDigitsLength = 10;

    /// <summary>
    /// Attempts to normalize a raw phone number into +91XXXXXXXXXX format.
    /// Supports E.164 (+91XXXXXXXXXX), spaced/hyphenated (+91 98450 10101), 91XXXXXXXXXX,
    /// leading-zero (09845010101), and 10-digit local (9845010101) Indian mobile numbers.
    /// </summary>
    public static bool TryNormalize(string? rawPhoneNumber, out string normalizedPhoneNumber, out string errorMessage)
    {
        normalizedPhoneNumber = string.Empty;

        if (string.IsNullOrWhiteSpace(rawPhoneNumber))
        {
            errorMessage = "Recipient phone number is required.";
            return false;
        }

        var trimmed = rawPhoneNumber.Trim();
        var hasLeadingPlus = trimmed.StartsWith('+');
        var digitsBuilder = new StringBuilder(trimmed.Length);

        for (var i = 0; i < trimmed.Length; i++)
        {
            var ch = trimmed[i];
            if (char.IsDigit(ch))
            {
                digitsBuilder.Append(ch);
            }
            else if (ch == '+')
            {
                if (i != 0)
                {
                    errorMessage = "Phone number '+' prefix may only appear at the beginning.";
                    return false;
                }
            }
            else if (ch is ' ' or '-' or '(' or ')')
            {
                continue;
            }
            else
            {
                errorMessage = "Phone number contains unsupported characters.";
                return false;
            }
        }

        var digits = digitsBuilder.ToString();
        string localDigits;

        if (hasLeadingPlus)
        {
            if (digits.Length != 12 || !digits.StartsWith("91", StringComparison.Ordinal))
            {
                errorMessage = "Phone number must be a valid Indian mobile number in +91 international format.";
                return false;
            }

            localDigits = digits[2..];
        }
        else if (digits.Length == LocalMobileDigitsLength)
        {
            localDigits = digits;
        }
        else if (digits.Length == 11 && digits[0] == '0')
        {
            localDigits = digits[1..];
        }
        else if (digits.Length == 12 && digits.StartsWith("91", StringComparison.Ordinal))
        {
            localDigits = digits[2..];
        }
        else
        {
            errorMessage = "Phone number must be a valid 10-digit Indian mobile number or +91 international number.";
            return false;
        }

        if (localDigits.Length != LocalMobileDigitsLength || localDigits[0] is < '6' or > '9')
        {
            errorMessage = "Indian mobile numbers must be 10 digits starting with 6, 7, 8, or 9.";
            return false;
        }

        normalizedPhoneNumber = string.Concat(IndiaCountryCode, localDigits);
        errorMessage = string.Empty;
        return true;
    }

    /// <summary>
    /// Masks a phone number for safe operational logging (e.g., "+91******0101").
    /// </summary>
    public static string MaskForLog(string? phoneNumber)
    {
        if (string.IsNullOrWhiteSpace(phoneNumber))
        {
            return "[empty]";
        }

        var trimmed = phoneNumber.Trim();
        if (trimmed.Length <= 4)
        {
            return "****";
        }

        return string.Concat(
            trimmed.StartsWith("+91", StringComparison.Ordinal) ? "+91" : string.Empty,
            "******",
            trimmed[^4..]);
    }
}
