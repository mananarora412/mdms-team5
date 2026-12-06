using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class EnterpriseDashboardViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? DashboardError { get; init; }
    public string? ChartError { get; init; }
    public string? MapError { get; init; }
    public EnterpriseMapSummaryApiResponse? MapSummary { get; init; }
    public string SelectedTimeRange { get; init; } = "Month";
    public IReadOnlyList<PeriodLinkViewModel> PeriodLinks { get; init; } = [];
    public PageHeaderViewModel Header { get; init; } = new("Enterprise Dashboard");
    public IReadOnlyList<StatCardViewModel> KpiCards { get; init; } = [];
    public ChartCardViewModel? ConsumptionChart { get; init; }
    public bool HasConsumptionData { get; init; }
    public string? ConsumptionSubtitle { get; init; }
    public DataTableViewModel RecentAlertsTable { get; init; } = new();
    public string? ViewAllAlertsUrl { get; init; }
    public string SelectedHeatmapRange { get; init; } = "Month";
    public IReadOnlyList<PeriodLinkViewModel> HeatmapPeriodLinks { get; init; } = [];
    public string? HeatmapError { get; init; }
    public EnterpriseHeatmapApiResponse? Heatmap { get; init; }
}
