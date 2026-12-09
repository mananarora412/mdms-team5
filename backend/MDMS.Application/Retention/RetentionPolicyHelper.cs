using MDMS.Application.Billing;

namespace MDMS.Application.Retention;

/// <summary>
/// Shared enterprise retention policy bounds, UTC cutoff calculations, and billing-period protection rules (M10.1 / A02).
/// </summary>
public static class RetentionPolicyHelper
{
    public const int MinRetentionDays = 1;
    public const int MaxRetentionDays = 3650;
    public const int DefaultDataRetentionDays = 365;
    public const int DefaultAuditLogRetentionDays = 180;
    public const int MaxSummaryLength = 500;

    public static readonly IReadOnlyList<string> SupportedDateFormats =
    [
        "dd/MM/yyyy",
        "MM/dd/yyyy",
        "yyyy-MM-dd"
    ];

    /// <summary>
    /// Validates a nullable retention period in days against the shared enterprise policy range (1..3650).
    /// </summary>
    public static bool TryValidateRetentionDays(int? days, string fieldName, out string? error)
    {
        if (!days.HasValue)
        {
            error = null;
            return true;
        }

        if (days.Value is < MinRetentionDays or > MaxRetentionDays)
        {
            error = $"{fieldName} must be between {MinRetentionDays} and {MaxRetentionDays} days.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// Computes the exclusive UTC cutoff timestamp for retention eligibility: records with timestamp &lt; cutoffUtc are eligible.
    /// </summary>
    public static DateTime ComputeUtcCutoff(DateTime referenceUtc, int retentionDays)
    {
        if (retentionDays is < MinRetentionDays or > MaxRetentionDays)
        {
            throw new ArgumentOutOfRangeException(
                nameof(retentionDays),
                retentionDays,
                $"Retention days must be between {MinRetentionDays} and {MaxRetentionDays}.");
        }

        var normalizedUtc = NormalizeUtc(referenceUtc);
        return normalizedUtc.AddDays(-retentionDays);
    }

    /// <summary>
    /// Computes the UTC start of the active business-timezone calendar month.
    /// Readings at or after this instant belong to the current active billing period and must be preserved regardless of retention days.
    /// </summary>
    public static DateTime ComputeActiveBillingPeriodStartUtc(DateTime referenceUtc, string? configuredTimeZoneId)
    {
        var normalizedUtc = NormalizeUtc(referenceUtc);
        var timeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(configuredTimeZoneId);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, timeZone);
        var localMonthStart = new DateTime(localNow.Year, localNow.Month, 1, 0, 0, 0, DateTimeKind.Unspecified);
        return TimeZoneInfo.ConvertTimeToUtc(localMonthStart, timeZone);
    }

    /// <summary>
    /// Truncates a retention summary string to fit EnterpriseSettings.LastRetentionSummary (varchar(500)).
    /// </summary>
    public static string TruncateSummary(string? summary)
    {
        if (string.IsNullOrWhiteSpace(summary))
        {
            return string.Empty;
        }

        var trimmed = summary.Trim();
        return trimmed.Length <= MaxSummaryLength
            ? trimmed
            : trimmed[..MaxSummaryLength];
    }

    private static DateTime NormalizeUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
}
