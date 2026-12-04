using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneReportsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneScopeError { get; init; }
    public string? ReportError { get; init; }
    public string? ValidationError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Reports & Analytics");
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public int? MeterId { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public bool HasActiveFilters { get; init; }
    public string ResetUrl { get; init; } = "#";
    public IReadOnlyList<SelectOptionViewModel> MeterOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public IReadOnlyList<StatCardViewModel> SummaryCards { get; init; } = [];
    public ChartCardViewModel? TrendChart { get; init; }
    public bool HasChartData { get; init; }
    public DataTableViewModel SummaryTable { get; init; } = new();
    public int TotalCount { get; init; }
    public string PeriodSummaryLabel { get; init; } = string.Empty;
    public string SelectedMeterLabel { get; init; } = "All meters in zone";
    public string TotalConsumptionDisplay { get; init; } = "—";
    public string AverageDailyDisplay { get; init; } = "—";
    public int ReadingCount { get; init; }
}
