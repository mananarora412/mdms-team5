namespace MDMS.Web.ViewModels;

public sealed class EndUserBillsViewModel
{
    public int? UserId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public string SelectedStatus { get; init; } = "All";

    public string SortBy { get; init; } = "billingMonth";

    public string SortDir { get; init; } = "desc";

    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 6;

    public int TotalCount { get; init; }

    public int TotalPages { get; init; }

    public PageHeaderViewModel Header { get; init; } = new(
        "Bills & Payments",
        "Your monthly electricity statements and payment history.",
        "End-user");

    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];

    public IReadOnlyList<EndUserBillColumnViewModel> Columns { get; init; } = [];

    public IReadOnlyList<EndUserBillRowViewModel> Rows { get; init; } = [];

    public PaginationViewModel? Pagination { get; init; }

    public string? ErrorMessage { get; init; }

    public RoleNavigationViewModel? Navigation { get; init; }
}

public sealed record EndUserBillColumnViewModel(
    string Key,
    string Label,
    string SortUrl,
    string? SortDirection,
    string Align = "left");

public sealed record EndUserBillRowViewModel(
    int BillId,
    string BillingMonthLabel,
    string UnitsLabel,
    string AmountLabel,
    string DueDateLabel,
    string? PaidOnLabel,
    StatusBadgeViewModel Status,
    bool IsPayable,
    string ViewUrl,
    string MeterNumberLabel = "—",
    string? LateFeeLabel = null);
