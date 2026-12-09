using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneAlertsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneScopeError { get; init; }
    public string? AlertsError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Alerts");
    public DataTableViewModel AlertsTable { get; init; } = new();
    public int TotalCount { get; init; }
    public string? Severity { get; init; }
    public string? RuleType { get; init; }
    public string? Status { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public bool HasActiveFilters { get; init; }
    public string ResetUrl { get; init; } = "#";
    public IReadOnlyList<SelectOptionViewModel> SeverityOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> RuleTypeOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public string? StatusMessage { get; init; }
    public string? ErrorMessage { get; init; }
}
