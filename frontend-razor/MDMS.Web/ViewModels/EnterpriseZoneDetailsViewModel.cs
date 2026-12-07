using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class EnterpriseZoneDetailsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneError { get; init; }
    public bool IsNotFound { get; init; }
    public string? TabError { get; init; }

    public ZoneDetailApiResponse? Zone { get; init; }
    public string? AdminPhone { get; init; }
    public string? AdminStatus { get; init; }
    public int AlertsCount { get; init; }
    public decimal CurrentConsumptionKwh { get; init; }
    public decimal PreviousConsumptionKwh { get; init; }
    public decimal ConsumptionChangePercent { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Zone Details");
    public IReadOnlyList<StatCardViewModel> SummaryCards { get; init; } = [];
    public string BackToZonesUrl { get; init; } = string.Empty;
    public string? ReturnUrl { get; init; }

    public string ActiveTab { get; init; } = "meters";
    public TabsViewModel Tabs { get; init; } = new("Zone details sections", []);

    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? Role { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(Search) ||
        !string.IsNullOrWhiteSpace(Status) ||
        !string.IsNullOrWhiteSpace(Role);
    public string ResetUrl { get; init; } = string.Empty;

    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> RoleOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public DataTableViewModel ActiveTable { get; init; } = new();
}
