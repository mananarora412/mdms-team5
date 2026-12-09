using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;

namespace MDMS.Web.Services.Formatting;

/// <summary>Formats UTC instants and stored monetary amounts using the live enterprise display settings.</summary>
public sealed class EnterpriseFormatting
{
    private static readonly ClientConfigurationApiResponse Defaults = new(15, "Asia/Kolkata", "INR", "dd/MM/yyyy", "English");
    private readonly ICurrentUserAccessor _currentUserAccessor;

    public EnterpriseFormatting(ICurrentUserAccessor currentUserAccessor) => _currentUserAccessor = currentUserAccessor;

    private ClientConfigurationApiResponse Config => _currentUserAccessor.ClientConfiguration ?? Defaults;

    public string CurrencyCode => Config.Currency;
    public TimeZoneInfo TimeZone => ResolveTimeZone();

    public string FormatCurrency(decimal amount, string? currencyCode = null)
    {
        var code = string.IsNullOrWhiteSpace(currencyCode) ? Config.Currency : currencyCode;
        var locale = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName switch
        {
            "hi" => "hi-IN",
            "kn" => "kn-IN",
            _ => "en-IN",
        };
        var culture = (CultureInfo)CultureInfo.GetCultureInfo(locale).Clone();
        var symbol = CultureInfo.GetCultures(CultureTypes.SpecificCultures)
            .Select(cultureInfo => new RegionInfo(cultureInfo.Name))
            .FirstOrDefault(region => string.Equals(region.ISOCurrencySymbol, code, StringComparison.OrdinalIgnoreCase))
            ?.CurrencySymbol;
        if (!string.IsNullOrWhiteSpace(symbol))
        {
            culture.NumberFormat.CurrencySymbol = symbol;
            return amount.ToString("C2", culture);
        }
        return $"{amount.ToString("N2", culture)} {code}";
    }

    public string FormatDate(DateOnly date)
    {
        var pattern = Config.DateFormat switch
        {
            "MM/dd/yyyy" => "MM/dd/yyyy",
            "yyyy-MM-dd" => "yyyy-MM-dd",
            "full" => "dddd, dd MMMM yyyy",
            _ => "dd/MM/yyyy",
        };
        return date.ToString(pattern, pattern == "full" ? CultureInfo.CurrentCulture : CultureInfo.InvariantCulture);
    }

    public string FormatFullDate(DateOnly date) => date.ToString("dddd, dd MMMM yyyy", CultureInfo.CurrentCulture);

    public string FormatDateTime(DateTime utcTimestamp)
    {
        var utc = utcTimestamp.Kind == DateTimeKind.Utc ? utcTimestamp : DateTime.SpecifyKind(utcTimestamp, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(utc, ResolveTimeZone()).ToString("g", CultureInfo.CurrentCulture);
    }

    public DateOnly Today => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, ResolveTimeZone()));

    private TimeZoneInfo ResolveTimeZone()
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(Config.TimeZone); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
    }
}
