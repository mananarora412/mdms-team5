using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneDashboardViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? DashboardError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Zone Dashboard");
    public IReadOnlyList<StatCardViewModel> KpiCards { get; init; } = [];
    public string SelectedRange { get; init; } = "Week";
    public ChartCardViewModel? WeeklyChart { get; init; }
    public ChartCardViewModel? MonthlyChart { get; init; }
    public bool HasWeeklyData { get; init; }
    public bool HasMonthlyData { get; init; }
    public string? WeeklyFooter { get; init; }
    public string? MonthlyFooter { get; init; }
    public string GenerateReportUrl { get; init; } = "#";
    public string AddMeterUrl { get; init; } = "#";
}
