namespace MDMS.Web.ViewModels;

public sealed class EndUserMeterDataViewModel
{
    public int? UserId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public int? SelectedMeterId { get; init; }

    public string SelectedTimeRange { get; init; } = "Week";

    public DateOnly? FromDate { get; init; }

    public DateOnly? ToDate { get; init; }

    public string? DateRangeError { get; init; }

    public bool HasActiveFilters => SelectedMeterId.HasValue || FromDate.HasValue || ToDate.HasValue;

    public PageHeaderViewModel Header { get; init; } = new(
        "Meter Data",
        "Explore detailed electricity usage and meter readings.",
        "End-user");

    public IReadOnlyList<SelectOptionViewModel> MeterOptions { get; init; } = [];

    public bool ShowMeterColumn { get; init; }

    public ChartCardViewModel ChartCard { get; init; } = new(
        "meter-data-comparison-chart",
        "Consumption comparison",
        "Current usage compared with the previous period.",
        TimeRange: new TimeRangeToggleViewModel("end-user-meter-data", "Week", ["Day", "Week", "Month"]));

    public EndUserConsumptionChartViewModel? ConsumptionChart { get; init; }

    public IReadOnlyList<EndUserMeterReadingRowViewModel> Readings { get; init; } = [];

    public int TotalReadings { get; init; }

    public PaginationViewModel? Pagination { get; init; }

    public string ResetUrl { get; init; } = "/user/meter-data";

    public string? ErrorMessage { get; init; }

    public string? ChartErrorMessage { get; init; }

    public string? ReadingsErrorMessage { get; init; }

    public RoleNavigationViewModel? Navigation { get; init; }
}

public sealed record EndUserMeterReadingRowViewModel(
    long ReadingId,
    string MeterNumber,
    string ReadingTimeLabel,
    string ReadingValueLabel,
    string DifferenceLabel,
    string NotesLabel);
