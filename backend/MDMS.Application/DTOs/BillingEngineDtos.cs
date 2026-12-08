using System.Text.Json;
using System.Text.Json.Serialization;

namespace MDMS.Application.DTOs;

public sealed record TariffSnapshotDocument(
    [property: JsonPropertyName("version")] int Version,
    [property: JsonPropertyName("mode")] string Mode,
    [property: JsonPropertyName("currency")] string Currency,
    [property: JsonPropertyName("slab1LimitKwh")] decimal Slab1LimitKwh,
    [property: JsonPropertyName("slab2LimitKwh")] decimal Slab2LimitKwh,
    [property: JsonPropertyName("slab1Rate")] decimal Slab1Rate,
    [property: JsonPropertyName("slab2Rate")] decimal Slab2Rate,
    [property: JsonPropertyName("slab3Rate")] decimal Slab3Rate,
    [property: JsonPropertyName("fixedCharge")] decimal FixedCharge,
    [property: JsonPropertyName("taxRate")] decimal TaxRate,
    [property: JsonPropertyName("fixedRatePerKwh")] decimal FixedRatePerKwh,
    [property: JsonPropertyName("lateFee")] decimal LateFee)
{
    public const int CurrentVersion = 1;
    public const decimal OfficialSlab1LimitKwh = 100m;
    public const decimal OfficialSlab2LimitKwh = 200m;

    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static TariffSnapshotDocument FromSnapshot(TariffConfigSnapshot snapshot, string currency = "INR")
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var normalizedCurrency = string.IsNullOrWhiteSpace(currency) ? "INR" : currency.Trim();

        return new TariffSnapshotDocument(
            Version: CurrentVersion,
            Mode: snapshot.Mode.ToString(),
            Currency: normalizedCurrency,
            Slab1LimitKwh: OfficialSlab1LimitKwh,
            Slab2LimitKwh: OfficialSlab2LimitKwh,
            Slab1Rate: snapshot.Slab1Rate,
            Slab2Rate: snapshot.Slab2Rate,
            Slab3Rate: snapshot.Slab3Rate,
            FixedCharge: snapshot.Mode == TariffMode.Slab ? snapshot.FixedCharge : 0m,
            TaxRate: snapshot.Mode == TariffMode.Slab ? snapshot.TaxRate : 0m,
            FixedRatePerKwh: snapshot.FixedTariffRatePerKwh,
            LateFee: snapshot.LateFee);
    }

    public TariffConfigSnapshot ToSnapshot()
    {
        if (!Enum.TryParse<TariffMode>(Mode, ignoreCase: true, out var parsedMode))
        {
            throw new FormatException($"Unsupported tariff mode '{Mode}' in TariffSnapshotJson.");
        }

        return new TariffConfigSnapshot(
            Mode: parsedMode,
            Slab1Rate: Slab1Rate,
            Slab2Rate: Slab2Rate,
            Slab3Rate: Slab3Rate,
            FixedCharge: FixedCharge,
            TaxRate: TaxRate,
            LateFee: LateFee,
            FixedTariffRatePerKwh: FixedRatePerKwh);
    }

    public static string Serialize(TariffConfigSnapshot snapshot, string currency = "INR") =>
        JsonSerializer.Serialize(FromSnapshot(snapshot, currency), SerializerOptions);

    public static TariffSnapshotDocument Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            throw new FormatException("TariffSnapshotJson cannot be empty.");
        }

        var doc = JsonSerializer.Deserialize<TariffSnapshotDocument>(json, SerializerOptions)
            ?? throw new FormatException("TariffSnapshotJson deserialized to null.");

        if (!Enum.TryParse<TariffMode>(doc.Mode, ignoreCase: true, out var parsedMode))
        {
            throw new FormatException($"Unsupported tariff mode '{doc.Mode}' in TariffSnapshotJson.");
        }

        return doc with
        {
            Version = doc.Version <= 0 ? CurrentVersion : doc.Version,
            Mode = parsedMode.ToString(),
            Currency = string.IsNullOrWhiteSpace(doc.Currency) ? "INR" : doc.Currency.Trim(),
            Slab1LimitKwh = doc.Slab1LimitKwh <= 0m ? OfficialSlab1LimitKwh : doc.Slab1LimitKwh,
            Slab2LimitKwh = doc.Slab2LimitKwh <= 0m ? OfficialSlab2LimitKwh : doc.Slab2LimitKwh
        };
    }
}

public sealed record TariffBreakdownResult(
    TariffMode Mode,
    decimal Units,
    decimal Slab1Units,
    decimal Slab1Amount,
    decimal Slab2Units,
    decimal Slab2Amount,
    decimal Slab3Units,
    decimal Slab3Amount,
    decimal EnergyCharge,
    decimal FixedCharge,
    decimal TaxAmount,
    decimal InitialTotal,
    decimal LateFee,
    decimal TotalWithLateFee);

public sealed record BillingPeriodInfo(
    DateOnly BillingMonth,
    DateOnly PeriodStartDate,
    DateOnly PeriodEndDate,
    DateTime PeriodStartUtc,
    DateTime PeriodEndExclusiveUtc,
    DateOnly ScheduledGenerationDate,
    DateOnly DueDate,
    string TimeZoneId);

public enum ConsumptionCoverageStatus
{
    Complete = 0,
    Partial = 1,
    ValidZeroConsumption = 2,
    NoUsableReadings = 3,
    NewlyCommissionedNoReadings = 4
}

public sealed record DailyConsumptionSummary(
    DateOnly ReadingDate,
    decimal Consumption,
    decimal ClosingMeterReading,
    bool HasReadings,
    int ReadingCount);

public sealed record MeterMonthlyConsumptionResult(
    int MeterId,
    string MeterNumber,
    string MeterStatus,
    DateOnly? InstalledDate,
    BillingPeriodInfo Period,
    decimal TotalConsumption,
    int DaysWithReadings,
    int TotalDaysInPeriod,
    int TotalReadingsCount,
    DateTime? FirstReadingUtc,
    DateTime? LastReadingUtc,
    decimal? OpeningReadingValue,
    decimal? ClosingReadingValue,
    ConsumptionCoverageStatus CoverageStatus,
    bool HasUsableReadings,
    IReadOnlyList<DailyConsumptionSummary> DailyBreakdown);

public sealed record DailyCostAllocationItem(
    DateOnly ReadingDate,
    decimal Consumption,
    decimal MeterReading,
    decimal EnergyCost,
    decimal FixedAndTaxCost,
    decimal Cost);

public sealed record DailyCostAllocationResult(
    decimal TotalConsumption,
    decimal EnergyCharge,
    decimal FixedCharge,
    decimal TaxAmount,
    decimal PreLateTotal,
    decimal LateFee,
    decimal TotalWithLateFee,
    IReadOnlyList<DailyCostAllocationItem> Days);
