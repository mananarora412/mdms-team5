using System.Globalization;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Shared IST (Asia/Kolkata, UTC+05:30) boundary, rounding, and period-calculation helpers
/// for analytics and reporting queries.
/// </summary>
internal static class ReportingTimeHelper
{
    public static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);
    public static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("IST", IstOffset, "India Standard Time", "India Standard Time");
    }

    public static DateTime ToIstDateTime(DateTime utcTime)
    {
        var normalizedUtc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, IstTimeZone);
    }

    public static DateOnly ToIstDate(DateTime utcTime) =>
        DateOnly.FromDateTime(ToIstDateTime(utcTime));

    public static DateTime IstDayStartUtc(DateOnly date) =>
        new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, IstOffset).UtcDateTime;

    public static DateTime IstDayEndExclusiveUtc(DateOnly date) =>
        IstDayStartUtc(date.AddDays(1));

    public static decimal Round2(decimal value) =>
        Math.Round(value, 2, MidpointRounding.AwayFromZero);

    public static decimal? CalculateDeltaPercent(decimal current, decimal previous)
    {
        if (previous <= 0m)
        {
            return null;
        }

        return Math.Round(((current - previous) / previous) * 100m, 1, MidpointRounding.AwayFromZero);
    }

    public static string FormatMonthDay(DateOnly date) =>
        date.ToString("MMM d", CultureInfo.InvariantCulture);

    public static string FormatMonthYear(DateOnly date) =>
        date.ToString("MMM yyyy", CultureInfo.InvariantCulture);

    public readonly record struct ConsumptionSample(int MeterId, DateTime ReadingTime, decimal Consumption, string? Notes);

    public static bool IsDailyRollup(DateTime readingTimeUtc, string? notes)
    {
        if (!string.IsNullOrWhiteSpace(notes)
            && notes.Contains("Simulated", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var utc = readingTimeUtc.Kind == DateTimeKind.Utc
            ? readingTimeUtc
            : DateTime.SpecifyKind(readingTimeUtc, DateTimeKind.Utc);
        var hasRollupNote = !string.IsNullOrWhiteSpace(notes)
            && notes.Contains("daily rollup", StringComparison.OrdinalIgnoreCase);
        return hasRollupNote || (utc.Hour == 23 && utc.Minute == 59 && utc.Second == 0 && utc.Millisecond == 0);
    }

    /// <summary>
    /// Prevents double counting when a meter has both hourly/sub-daily readings and a daily rollup
    /// reading for the same UTC or IST calendar day.
    /// </summary>
    public static List<ConsumptionSample> DeduplicateHourlyAndDailyRollups(IEnumerable<ConsumptionSample> samples)
    {
        var list = samples as List<ConsumptionSample> ?? samples.ToList();
        if (list.Count <= 1)
        {
            return list;
        }

        var utcDaysWithHourly = new HashSet<(int MeterId, DateOnly UtcDate)>();
        var istDaysWithHourly = new HashSet<(int MeterId, DateOnly IstDate)>();

        foreach (var s in list)
        {
            if (IsDailyRollup(s.ReadingTime, s.Notes))
            {
                continue;
            }

            var utc = s.ReadingTime.Kind == DateTimeKind.Utc
                ? s.ReadingTime
                : DateTime.SpecifyKind(s.ReadingTime, DateTimeKind.Utc);
            utcDaysWithHourly.Add((s.MeterId, DateOnly.FromDateTime(utc)));
            istDaysWithHourly.Add((s.MeterId, ToIstDate(utc)));
        }

        if (utcDaysWithHourly.Count == 0)
        {
            return list;
        }

        var result = new List<ConsumptionSample>(list.Count);
        foreach (var s in list)
        {
            if (IsDailyRollup(s.ReadingTime, s.Notes))
            {
                var utc = s.ReadingTime.Kind == DateTimeKind.Utc
                    ? s.ReadingTime
                    : DateTime.SpecifyKind(s.ReadingTime, DateTimeKind.Utc);
                if (utcDaysWithHourly.Contains((s.MeterId, DateOnly.FromDateTime(utc)))
                    || istDaysWithHourly.Contains((s.MeterId, ToIstDate(utc))))
                {
                    continue;
                }
            }

            result.Add(s);
        }

        return result;
    }
}
