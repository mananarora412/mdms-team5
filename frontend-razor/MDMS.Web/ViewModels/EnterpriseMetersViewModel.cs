using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class MeterPreviewFormInput
{
    public int? MeterId { get; set; }

    [Required(ErrorMessage = "Meter number is required.")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Meter number must be between 3 and 50 characters.")]
    public string MeterNumber { get; set; } = string.Empty;

    [StringLength(200, ErrorMessage = "Address cannot exceed 200 characters.")]
    public string? Address { get; set; }

    public int? ZoneId { get; set; }
    public int? OwnerUserId { get; set; }
    public DateOnly? InstalledDate { get; set; }
    public decimal? LastReading { get; set; }

    [Required(ErrorMessage = "Tariff category is required.")]
    [StringLength(50, ErrorMessage = "Tariff category cannot exceed 50 characters.")]
    public string TariffCategory { get; set; } = string.Empty;
}

public sealed record EnterpriseMeterOwnerOption(int UserId, string FullName, int? ZoneId);

public sealed class EnterpriseMetersViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? MetersError { get; init; }
    public string? ChartError { get; init; }
    public BulkMeterCommandSummaryApiResponse? CommandSummary { get; init; }
    public PagedApiResponse<BulkMeterCommandRequestApiResponse>? CommandHistory { get; init; }
    public string? CommandHistoryError { get; init; }
    public BulkMeterCommandSummaryApiResponse? SelectedCommand { get; init; }
    public IReadOnlyList<MeterCommandApiResponse> SelectedCommandResults { get; init; } = [];
    public long? CommandRequestId { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Meter Management");

    public string? Search { get; init; }
    public int? ZoneId { get; init; }
    public string? Status { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public bool HasActiveFilters => !string.IsNullOrWhiteSpace(Search) || ZoneId.HasValue || !string.IsNullOrWhiteSpace(Status);
    public string ResetUrl { get; init; } = string.Empty;

    public DataTableViewModel MetersTable { get; init; } = new();
    public IReadOnlyList<SelectOptionViewModel> ZoneOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> TariffOptions { get; init; } = [];
    public IReadOnlyList<EnterpriseMeterOwnerOption> ConsumerOptions { get; init; } = [];

    public ChartCardViewModel? ConsumptionChart { get; init; }
    public bool HasConsumptionData { get; init; }

    public MeterDetailApiResponse? SelectedMeterDetail { get; init; }
    public string? MeterDetailError { get; init; }
    public string CloseDetailUrl { get; init; } = string.Empty;

    public MeterPreviewFormInput FormInput { get; init; } = new();
    public IReadOnlyDictionary<string, string> FormErrors { get; init; } = new Dictionary<string, string>();
    public bool OpenEditModal { get; init; }
    public string? PreviewNotice { get; init; }
}
