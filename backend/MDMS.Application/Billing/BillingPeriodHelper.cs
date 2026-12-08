using System.Globalization;
using MDMS.Application.DTOs;

namespace MDMS.Application.Billing;

/// <summary>
/// Pure business-timezone billing-period and due-date utilities (M06.1).
/// Uses half-open UTC intervals [PeriodStartUtc, PeriodEndExclusiveUtc) derived from local calendar months.
/// </summary>
public static class BillingPeriodHelper
{
    public const string DefaultTimeZoneId = "Asia/Kolkata";
    public static readonly TimeSpan DefaultIstOffset = TimeSpan.FromHours(5.5);
    public static readonly TimeZoneInfo DefaultIstTimeZone = ResolveDefaultIstTimeZone();

    public static TimeZoneInfo ResolveTimeZone(string? configuredTimeZoneId)
    {
        if (string.IsNullOrWhiteSpace(configuredTimeZoneId))
        {
            return DefaultIstTimeZone;
        }

        var trimmed = configuredTimeZoneId.Trim();
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(trimmed);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new ArgumentException($"Configured business timezone '{trimmed}' is invalid.", nameof(configuredTimeZoneId), ex);
        }
    }

    public static TimeZoneInfo ResolveTimeZoneOrDefault(string? configuredTimeZoneId)
    {
        if (string.IsNullOrWhiteSpace(configuredTimeZoneId))
        {
            return DefaultIstTimeZone;
        }

        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(configuredTimeZoneId.Trim());
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            return DefaultIstTimeZone;
        }
    }

    public static bool TryParseBillingMonth(string? billingMonthText, out DateOnly billingMonth)
    {
        if (string.IsNullOrWhiteSpace(billingMonthText))
        {
            billingMonth = default;
            return false;
        }

        if (DateOnly.TryParseExact(
                billingMonthText.Trim(),
                "yyyy-MM",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            billingMonth = new DateOnly(parsed.Year, parsed.Month, 1);
            return true;
        }

        billingMonth = default;
        return false;
    }

    public static BillingPeriodInfo GetPeriod(string billingMonthText, TimeZoneInfo timeZone)
    {
        if (!TryParseBillingMonth(billingMonthText, out var billingMonth))
        {
            throw new FormatException($"BillingMonth '{billingMonthText}' must be in yyyy-MM format.");
        }

        return GetPeriod(billingMonth, timeZone);
    }

    public static BillingPeriodInfo GetPeriod(DateOnly billingMonth, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var monthStart = new DateOnly(billingMonth.Year, billingMonth.Month, 1);
        var nextMonthStart = monthStart.AddMonths(1);
        var monthEnd = nextMonthStart.AddDays(-1);

        var localStart = new DateTime(monthStart.Year, monthStart.Month, monthStart.Day, 0, 0, 0, DateTimeKind.Unspecified);
        var localEndExclusive = new DateTime(nextMonthStart.Year, nextMonthStart.Month, nextMonthStart.Day, 0, 0, 0, DateTimeKind.Unspecified);

        var periodStartUtc = TimeZoneInfo.ConvertTimeToUtc(localStart, timeZone);
        var periodEndExclusiveUtc = TimeZoneInfo.ConvertTimeToUtc(localEndExclusive, timeZone);

        // Normal schedule generates on the 1st of the following month with payment due on the 12th of that month.
        var scheduledGenerationDate = nextMonthStart;
        var dueDate = nextMonthStart.AddDays(11);

        return new BillingPeriodInfo(
            BillingMonth: monthStart,
            PeriodStartDate: monthStart,
            PeriodEndDate: monthEnd,
            PeriodStartUtc: periodStartUtc,
            PeriodEndExclusiveUtc: periodEndExclusiveUtc,
            ScheduledGenerationDate: scheduledGenerationDate,
            DueDate: dueDate,
            TimeZoneId: timeZone.Id);
    }

    public static DateOnly ToBusinessDate(DateTime utcTime, TimeZoneInfo timeZone)
    {
        ArgumentNullException.ThrowIfNull(timeZone);

        var normalizedUtc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);

        var localTime = TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, timeZone);
        return DateOnly.FromDateTime(localTime);
    }

    public static bool IsPeriodCompleted(DateOnly billingMonth, DateTime utcNow, TimeZoneInfo timeZone)
    {
        var normalizedUtc = utcNow.Kind == DateTimeKind.Utc
            ? utcNow
            : DateTime.SpecifyKind(utcNow, DateTimeKind.Utc);
        var period = GetPeriod(billingMonth, timeZone);
        return normalizedUtc >= period.PeriodEndExclusiveUtc;
    }

    public static DateOnly GetDefaultPrecedingBillingMonth(DateTime utcNow, TimeZoneInfo timeZone)
    {
        var localDate = ToBusinessDate(utcNow, timeZone);
        return new DateOnly(localDate.Year, localDate.Month, 1).AddMonths(-1);
    }

    private static TimeZoneInfo ResolveDefaultIstTimeZone()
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

        return TimeZoneInfo.CreateCustomTimeZone("IST", DefaultIstOffset, "India Standard Time", "India Standard Time");
    }
}
