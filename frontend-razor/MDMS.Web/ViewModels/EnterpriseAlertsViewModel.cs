using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class EnterpriseAlertsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? AlertsError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Alerts");

    public string? Search { get; init; }
    public int? ZoneId { get; init; }
    public string? Severity { get; init; }
    public string? Status { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(Search)
        || ZoneId.HasValue
        || !string.IsNullOrWhiteSpace(Severity)
        || !string.IsNullOrWhiteSpace(Status);
    public string ResetUrl { get; init; } = string.Empty;

    public DataTableViewModel AlertsTable { get; init; } = new();
    public IReadOnlyList<SelectOptionViewModel> ZoneOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> SeverityOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public string? StatusMessage { get; init; }
    public string? ErrorMessage { get; init; }
}
