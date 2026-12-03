using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed record AuditStatusSummaryViewModel(
    string Label,
    int Count,
    decimal Percentage,
    string ToneClass);

public sealed class EnterpriseAuditLogsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? AuditLogsError { get; init; }
    public string? FilterValidationError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Enterprise Audit Logs");

    public string? Search { get; init; }
    public int? FilterUserId { get; init; }
    public string? Status { get; init; }
    public string? ActionFilter { get; init; }
    public string? From { get; init; }
    public string? To { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }

    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(Search)
        || FilterUserId.HasValue
        || !string.IsNullOrWhiteSpace(Status)
        || !string.IsNullOrWhiteSpace(ActionFilter)
        || !string.IsNullOrWhiteSpace(From)
        || !string.IsNullOrWhiteSpace(To);

    public string ResetUrl { get; init; } = string.Empty;

    public bool HasSummaryCounts { get; init; }
    public IReadOnlyList<StatCardViewModel> SummaryCards { get; init; } = [];
    public IReadOnlyList<AuditStatusSummaryViewModel> StatusBreakdown { get; init; } = [];

    public DataTableViewModel AuditLogsTable { get; init; } = new();
    public IReadOnlyList<SelectOptionViewModel> UserOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> ActionOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
}
