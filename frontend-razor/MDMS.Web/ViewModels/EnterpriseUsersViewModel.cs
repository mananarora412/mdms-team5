using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class EnterpriseUserWriteFormInput
{
    public int UserId { get; set; }
    [System.ComponentModel.DataAnnotations.Required, System.ComponentModel.DataAnnotations.StringLength(150, MinimumLength = 2)]
    public string FullName { get; set; } = string.Empty;
    [System.ComponentModel.DataAnnotations.StringLength(15)]
    public string? Phone { get; set; }
    public string Role { get; set; } = "ZoneAdmin";
    public int? ZoneId { get; set; }
}

public sealed class EnterpriseUsersViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? UsersError { get; init; }
    public string? AnalyticsError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("User & Role Management");

    public string ActiveTab { get; init; } = "admins";
    public TabsViewModel Tabs { get; init; } = new("User populations", []);

    public string? Search { get; init; }
    public string? Role { get; init; }
    public int? ZoneId { get; init; }
    public string? Status { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public bool HasActiveFilters =>
        !string.IsNullOrWhiteSpace(Search) ||
        ZoneId.HasValue ||
        !string.IsNullOrWhiteSpace(Status) ||
        (ActiveTab == "admins" && !string.Equals(Role, "ZoneAdmin", StringComparison.OrdinalIgnoreCase));
    public string ResetUrl { get; init; } = string.Empty;

    public DataTableViewModel UsersTable { get; init; } = new();
    public IReadOnlyList<SelectOptionViewModel> AdminRoleOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> ZoneOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];

    public int SelectedYear { get; init; }
    public IReadOnlyList<SelectOptionViewModel> YearOptions { get; init; } = [];
    public UserStatusAnalyticsApiResponse? StatusAnalytics { get; init; }
    public ChartCardViewModel? StatusDonutChart { get; init; }
    public bool HasAnalyticsData { get; init; }

    public UserDetailApiResponse? SelectedUserDetail { get; init; }
    public string? UserDetailError { get; init; }
    public string CloseDetailUrl { get; init; } = string.Empty;
}
