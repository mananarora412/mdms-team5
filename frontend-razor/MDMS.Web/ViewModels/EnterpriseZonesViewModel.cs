using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed record ZoneAdminOptionViewModel(int UserId, string FullName, string? ZoneName, int? ZoneId, bool Selected = false);

public sealed class ZonePreviewFormInput
{
    public int? ZoneId { get; set; }

    [Required(ErrorMessage = "Zone name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Zone name must be between 2 and 100 characters.")]
    public string ZoneName { get; set; } = string.Empty;

    [Range(1, int.MaxValue, ErrorMessage = "Select a valid Zone Admin.")]
    public int? AdminUserId { get; set; }

    [Required(ErrorMessage = "Location is required.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Location must be between 2 and 150 characters.")]
    public string Location { get; set; } = string.Empty;

    [Required(ErrorMessage = "Pincode is required.")]
    [RegularExpression(@"^\d{6}$", ErrorMessage = "Pincode must be a 6-digit number.")]
    public string Pincode { get; set; } = string.Empty;

    [StringLength(300, ErrorMessage = "Description cannot exceed 300 characters.")]
    public string? Description { get; set; }
    public bool CreateNewAdmin { get; set; }
    [StringLength(150, MinimumLength = 2)] public string? NewAdminFullName { get; set; }
    [System.ComponentModel.DataAnnotations.EmailAddress] [StringLength(150)] public string? NewAdminEmail { get; set; }
    [StringLength(15)] public string? NewAdminPhone { get; set; }
    public decimal? Latitude { get; set; }
    public decimal? Longitude { get; set; }
}

public sealed class EnterpriseZonesViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZonesError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Zone Management");

    public string? Search { get; init; }
    public string? Status { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public int TotalCount { get; init; }
    public bool HasActiveFilters => !string.IsNullOrWhiteSpace(Search) || !string.IsNullOrWhiteSpace(Status);
    public string ResetUrl { get; init; } = string.Empty;

    public DataTableViewModel ZonesTable { get; init; } = new();
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public IReadOnlyList<ZoneAdminOptionViewModel> ZoneAdminOptions { get; init; } = [];

    public ZonePreviewFormInput FormInput { get; init; } = new();
    public IReadOnlyDictionary<string, string> FormErrors { get; init; } = new Dictionary<string, string>();
    public bool OpenFormModal { get; init; }
    public string? PreviewNotice { get; init; }
}
