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
    public ChartCardViewModel? ActiveChart { get; init; }
    public bool HasChartData { get; init; }
    public string? ChartError { get; init; }
    public string? LastSyncedAt { get; init; }
    public string GenerateReportUrl { get; init; } = "#";
    public string AddMeterUrl { get; init; } = "#";
}
