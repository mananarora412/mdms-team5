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
}
