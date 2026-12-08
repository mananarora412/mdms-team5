using System.Globalization;

namespace MDMS.Web.Helpers;

public static class ChartContextHelper
{
    public static string? FormatDateRange(DateOnly? from, DateOnly? to, CultureInfo? culture = null)
    {
        if (!from.HasValue || !to.HasValue)
        {
            return null;
        }

        var fmtCulture = culture ?? CultureInfo.CurrentCulture;
        var start = from.Value;
        var end = to.Value;

        if (start == end)
        {
            return start.ToString("d MMM yyyy", fmtCulture);
        }

        if (start.Year == end.Year && start.Month == end.Month)
        {
            return $"{start.Day}–{end.Day} {start.ToString("MMM yyyy", fmtCulture)}";
        }

        if (start.Year == end.Year)
        {
            return $"{start.ToString("d MMM", fmtCulture)} – {end.ToString("d MMM yyyy", fmtCulture)}";
        }

        return $"{start.ToString("d MMM yyyy", fmtCulture)} – {end.ToString("d MMM yyyy", fmtCulture)}";
    }

    public static string FormatGranularityLabel(string? granularity) =>
        (granularity ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "hourly" => "Hourly consumption",
            "weekly" => "Weekly consumption",
            "monthly" => "Monthly consumption",
            _ => "Daily consumption",
        };
}
