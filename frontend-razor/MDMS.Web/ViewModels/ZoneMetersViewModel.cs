using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneMeterPreviewFormInput
{
    public int? MeterId { get; set; }

    [Required(ErrorMessage = "Meter number is required.")]
    [StringLength(40, MinimumLength = 3, ErrorMessage = "Meter number must be between 3 and 40 characters.")]
    public string MeterNumber { get; set; } = string.Empty;

    [Required(ErrorMessage = "Please select a zone customer as the meter owner.")]
    [Range(1, int.MaxValue, ErrorMessage = "Please select a valid customer.")]
    public int? OwnerUserId { get; set; }

    [Required(ErrorMessage = "Tariff category is required.")]
    [StringLength(40, ErrorMessage = "Tariff category must be 40 characters or fewer.")]
    public string TariffCategory { get; set; } = string.Empty;

    [Required(ErrorMessage = "Installed date is required.")]
    [DataType(DataType.Date)]
    public DateOnly? InstalledDate { get; set; }

    [StringLength(200, ErrorMessage = "Service address must be 200 characters or fewer.")]
    public string? Address { get; set; }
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
    public ZoneMeterPreviewFormInput FormInput { get; init; } = new();
    public IReadOnlyDictionary<string, string> FormErrors { get; init; } = new Dictionary<string, string>();
    public bool OpenFormModal { get; init; }
    public string FormMode { get; init; } = "add";
    public string? PreviewNotice { get; init; }
}
