using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class EnterpriseBillGenerationForm
{
    public string BillingMonth { get; set; } = string.Empty;
    public string GenerationScope { get; set; } = "all";
    public string? MeterIds { get; set; }
}

public sealed class EnterpriseBillingViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? BillsError { get; init; }
    public string? GenerationError { get; init; }
    public string? BillingMonthError { get; init; }
    public string? MeterSelectionError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Billing Management");
    public string? Search { get; init; }
    public string? Status { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public string ResetUrl { get; init; } = string.Empty;
    public DataTableViewModel BillsTable { get; init; } = new();
    public EnterpriseBillGenerationForm GenerationForm { get; init; } = new();
    public GenerateBillsApiResponse? GenerationPreview { get; init; }
    public GenerateBillsApiResponse? GenerationResult { get; init; }
    public IReadOnlyList<MeterListItemApiResponse> GenerationMeters { get; init; } = [];
    public IReadOnlyList<int> SelectedMeterIds { get; init; } = [];
}

public sealed record EnterpriseBillDetailsViewModel(BillDetailApiResponse Bill, string BackUrl);
