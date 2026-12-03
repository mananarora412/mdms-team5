using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed record PeriodLinkViewModel(
    string Value,
    string Label,
    string Url,
    bool IsSelected);

public sealed record ZoneConsumptionComparisonRowViewModel(
    int ZoneId,
    string ZoneName,
    string CurrentConsumptionDisplay,
    string PreviousConsumptionDisplay,
    string ChangeDisplay,
    bool? IsPositiveChange,
    bool HasData);

public sealed record ZoneDistributionItemViewModel(
    int ZoneId,
    string ZoneName,
    int Count,
    decimal SharePercent);

public sealed class EnterpriseReportsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ReportError { get; init; }
    public string? ZonesError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Reports & Analytics");

    public int? ZoneId { get; init; }
    public string SelectedZoneLabel { get; init; } = "All Zones";
    public IReadOnlyList<SelectOptionViewModel> ZoneOptions { get; init; } = [];

    public string SelectedTimeRange { get; init; } = "Month";
    public IReadOnlyList<PeriodLinkViewModel> PeriodLinks { get; init; } = [];
    public string? SelectedPeriodDisplay { get; init; }
    public string? ComparisonPeriodDisplay { get; init; }

    public IReadOnlyList<StatCardViewModel> KpiCards { get; init; } = [];

    public ChartCardViewModel? ComparisonChart { get; init; }
    public bool HasComparisonData { get; init; }
    public IReadOnlyList<string> MissingDataZones { get; init; } = [];

    public IReadOnlyList<ZoneConsumptionComparisonRowViewModel> ComparisonRows { get; init; } = [];
    public IReadOnlyList<ZoneDistributionItemViewModel> MeterDistribution { get; init; } = [];
    public IReadOnlyList<ZoneDistributionItemViewModel> ConsumerDistribution { get; init; } = [];
}
