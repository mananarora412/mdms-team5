using MDMS.Application.Exceptions;

namespace MDMS.Application.Payments;

/// <summary>
/// Converts persisted decimal bill amounts into integer minor units using exact decimal arithmetic.
/// </summary>
public static class CurrencyMinorUnitHelper
{
    private static readonly Dictionary<string, int> MinorUnitMultipliers = new(StringComparer.OrdinalIgnoreCase)
    {
        ["INR"] = 100
    };

    public static string NormalizeSupportedCurrency(string? currency)
    {
        if (string.IsNullOrWhiteSpace(currency))
        {
            throw PaymentOperationException.Validation("currency", "Bill currency is missing.", "invalid_currency");
        }

        var normalized = currency.Trim().ToUpperInvariant();
        if (!MinorUnitMultipliers.ContainsKey(normalized))
        {
            throw PaymentOperationException.Validation(
                "currency",
                $"Currency '{normalized}' is not supported for payments.",
                "unsupported_currency");
        }

        return normalized;
    }

    public static long ToMinorUnits(decimal amount, string? currency)
    {
        var normalizedCurrency = NormalizeSupportedCurrency(currency);

        if (amount <= 0m)
        {
            throw PaymentOperationException.Conflict(
                "invalid_payable_amount",
                "Bill payable amount must be greater than zero.");
        }

        var multiplier = MinorUnitMultipliers[normalizedCurrency];
        var scaled = amount * multiplier;
        if (decimal.Truncate(scaled) != scaled)
        {
            throw PaymentOperationException.Validation(
                "amount",
                $"Amount {amount} has more decimal places than supported by {normalizedCurrency}.",
                "invalid_amount_precision");
        }

        try
        {
            return checked((long)scaled);
        }
        catch (OverflowException ex)
        {
            throw new PaymentOperationException(
                400,
                "amount_overflow",
                "Invalid payment amount.",
                "Bill payable amount exceeds supported minor-unit range.",
                innerException: ex);
        }
    }
}
