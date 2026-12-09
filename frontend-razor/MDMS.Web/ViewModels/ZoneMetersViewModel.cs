using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneMeterPreviewFormInput
{
    public int? MeterId { get; set; }

    [Required(ErrorMessage = "Meter ID is required.")]
    [StringLength(24, MinimumLength = 4, ErrorMessage = "Meter ID must be between 4 and 24 characters.")]
    [RegularExpression("^[A-Za-z0-9-]+$", ErrorMessage = "Meter ID may only contain letters, numbers, and hyphens.")]
    public string MeterNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please select a zone customer as the meter owner.")]
    [Range(1, int.MaxValue, ErrorMessage = "Please select a valid customer.")]
    public int? OwnerUserId { get; set; }

    [Required(ErrorMessage = "Tariff category is required.")]
    [StringLength(40, ErrorMessage = "Tariff category must be 40 characters or fewer.")]
    public string TariffCategory { get; set; } = string.Empty;

    public string Status { get; set; } = "Active";

    [Required(ErrorMessage = "Installed date is required.")]
    [DataType(DataType.Date)]
    public DateOnly? InstalledDate { get; set; }

    [Range(typeof(decimal), "0", "9999999999.99", ErrorMessage = "Reading must be a non-negative number.")]
    public decimal? LastReading { get; set; } = 0m;

    [Required(ErrorMessage = "Service address is required.")]
    [StringLength(200, MinimumLength = 5, ErrorMessage = "Service address must be between 5 and 200 characters.")]
    public string? Address { get; set; }

    [Range(-90, 90, ErrorMessage = "Latitude must be between -90 and 90.")]
    public decimal? Latitude { get; set; }

    [Range(-180, 180, ErrorMessage = "Longitude must be between -180 and 180.")]
    public decimal? Longitude { get; set; }
}

public sealed class ZoneMetersViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneScopeError { get; init; }
    public string? MetersError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Meter Management");
    public DataTableViewModel MetersTable { get; init; } = new();
    public int TotalCount { get; init; }
    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public bool HasActiveFilters { get; init; }
    public string ResetUrl { get; init; } = "#";
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> OwnerOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> TariffOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> MeterStatusOptions { get; init; } = [];
    public ZoneMeterPreviewFormInput FormInput { get; init; } = new();
    public IReadOnlyDictionary<string, string> FormErrors { get; init; } = new Dictionary<string, string>();
    public bool OpenFormModal { get; init; }
    public string FormMode { get; init; } = "add";
    public string? FormErrorMessage { get; init; }
    public string? StatusMessage { get; init; }
    public string? ErrorMessage { get; init; }
    public bool OpenImportModal { get; init; }
    public MeterImportPreviewApiResponse? ImportPreview { get; init; }
    public string? ImportPreviewPayloadJson { get; init; }
    public string? ImportErrorMessage { get; init; }
    public BulkMeterDeactivationApiResponse? BulkResult { get; init; }
    public PagedApiResponse<BulkMeterCommandRequestApiResponse>? CommandHistory { get; init; }
    public BulkMeterCommandSummaryApiResponse? SelectedCommand { get; init; }
    public IReadOnlyList<MeterCommandApiResponse> SelectedCommandResults { get; init; } = [];
    public string? CommandHistoryError { get; init; }
    public long? CommandRequestId { get; init; }
    public string CommandIdempotencyKey { get; init; } = Guid.NewGuid().ToString("N");
}
