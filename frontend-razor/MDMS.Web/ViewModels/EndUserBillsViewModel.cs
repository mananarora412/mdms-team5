namespace MDMS.Web.ViewModels;

public sealed class EndUserBillsViewModel
{
    public int? UserId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public string CustomerEmail { get; init; } = string.Empty;

    public string ActiveTab { get; init; } = "bills";

    public TabsViewModel? Tabs { get; init; }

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

    public string HistoryStatus { get; init; } = "All";

    public string HistoryProvider { get; init; } = "All";

    public string? HistorySearch { get; init; }

    public string HistorySortBy { get; init; } = "createdAtUtc";

    public string HistorySortDir { get; init; } = "desc";

    public int HistoryPage { get; init; } = 1;

    public int HistoryPageSize { get; init; } = 8;

    public int HistoryTotalCount { get; init; }

    public int HistoryTotalPages { get; init; }

    public IReadOnlyList<SelectOptionViewModel> HistoryStatusOptions { get; init; } = [];

    public IReadOnlyList<SelectOptionViewModel> HistoryProviderOptions { get; init; } = [];

    public IReadOnlyList<EndUserBillColumnViewModel> HistoryColumns { get; init; } = [];

    public IReadOnlyList<EndUserPaymentHistoryRowViewModel> HistoryRows { get; init; } = [];

    public PaginationViewModel? HistoryPagination { get; init; }

    public string? HistoryErrorMessage { get; init; }

    public bool HistoryPermissionDenied { get; init; }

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
    string? LateFeeLabel = null,
    decimal TotalAmountValue = 0m,
    decimal? LateFeeValue = null,
    string Currency = "INR");

public sealed record EndUserPaymentHistoryRowViewModel(
    long PaymentTransactionId,
    int BillId,
    string TimestampLabel,
    string BillingMonthLabel,
    string MeterNumberLabel,
    string Provider,
    string PaymentMethodLabel,
    string AmountLabel,
    StatusBadgeViewModel Status,
    bool IsSucceeded,
    string ReferenceLabel,
    string? FailureReason,
    string ViewBillUrl,
    string ReceiptDownloadUrl);
