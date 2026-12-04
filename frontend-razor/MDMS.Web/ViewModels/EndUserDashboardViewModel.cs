namespace MDMS.Web.ViewModels;

public sealed class EndUserDashboardViewModel
{
    public int? UserId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public int? ZoneId { get; init; }

    public string? ZoneName { get; init; }

    public int MeterCount { get; init; }

    public int ActiveMeterCount { get; init; }

    public int? SourceMeterId { get; init; }

    public string? SourceMeterNumber { get; init; }

    public DateTime? LastSyncedAt { get; init; }

    public string? LastReadingSource { get; init; }

    public DateOnly? LatestReadingDate { get; init; }

    public string TodayDateLabel { get; init; } = string.Empty;

    public string LastSyncedLabel { get; init; } = "—";

    public decimal CurrentConsumptionKwh { get; init; }

    public decimal LatestDayConsumptionKwh { get; init; }

    public bool HasConsumptionData { get; init; }

    public int? CurrentBillId { get; init; }

    public DateOnly? CurrentBillingMonth { get; init; }

    public decimal? CurrentBillAmount { get; init; }

    public DateOnly? CurrentBillDueDate { get; init; }

    public string? CurrentBillStatus { get; init; }

    public decimal OutstandingBalance { get; init; }

    public int UnpaidBillCount { get; init; }

    public decimal? LastPaymentAmount { get; init; }

    public DateOnly? LastPaidOn { get; init; }

    public string Unit { get; init; } = "kWh";

    public string Currency { get; init; } = "INR";

    public IReadOnlyList<EndUserDashboardMeterViewModel> Meters { get; init; } = [];

    public PageHeaderViewModel? Header { get; init; }

    public IReadOnlyList<StatCardViewModel> SummaryCards { get; init; } = [];

    public IReadOnlyList<EndUserQuickActionViewModel> QuickActions { get; init; } = [];

    public string SelectedTimeRange { get; init; } = "Week";

    public ChartCardViewModel ChartCard { get; init; } = new(
        "end-user-consumption-chart",
        "Consumption overview",
        TimeRange: new TimeRangeToggleViewModel("end-user-consumption", "Week"));

    public EndUserConsumptionChartViewModel? ConsumptionChart { get; init; }

    public bool IsLoading { get; init; }

    public bool HasDashboardData => !IsLoading && ErrorMessage is null && UserId is > 0;

    public bool IsDashboardEmpty => HasDashboardData && !HasConsumptionData && MeterCount == 0 && CurrentBillId is null;

    public bool IsChartEmpty => ChartErrorMessage is null && (ConsumptionChart is null || !ConsumptionChart.HasData || ConsumptionChart.Points.Count == 0);

    public string? ErrorMessage { get; init; }

    public string? ChartErrorMessage { get; init; }

    public RoleNavigationViewModel? Navigation { get; init; }
}

public sealed record EndUserDashboardMeterViewModel(
    int MeterId,
    string MeterNumber,
    string Status,
    string? TariffCategory,
    decimal? LastReading,
    DateTime? LastSyncedAt,
    string? LastReadingSource);

public sealed record EndUserQuickActionViewModel(
    string Key,
    string Label,
    string Description,
    string Url);

public sealed record EndUserConsumptionChartViewModel(
    string TimeRange,
    string Granularity,
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string Unit,
    decimal TotalCurrentKwh,
    decimal TotalPreviousKwh,
    decimal AveragePerBucketKwh,
    decimal? ChangePercent,
    string? PeakLabel,
    decimal? PeakKwh,
    bool HasData,
    IReadOnlyList<EndUserChartPointViewModel> Points);

public sealed record EndUserChartPointViewModel(
    string Label,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal CurrentKwh,
    decimal PreviousKwh,
    bool HasData);
