using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneMeterDetailsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneScopeError { get; init; }
    public string? MeterError { get; init; }
    public bool IsNotFound { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Meter Details");
    public string BackToMetersUrl { get; init; } = "#";
    public MeterDetailApiResponse? Meter { get; init; }
    public string SelectedRange { get; init; } = "Week";
    public ChartCardViewModel? UsageChart { get; init; }
    public string? ChartError { get; init; }
    public bool HasChartData { get; init; }
    public string? ReadingsError { get; init; }
    public DataTableViewModel ReadingsTable { get; init; } = new();
    public int ReadingsTotalCount { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public string? ReturnUrl { get; init; }
    public string? ExportErrorMessage { get; init; }
}
