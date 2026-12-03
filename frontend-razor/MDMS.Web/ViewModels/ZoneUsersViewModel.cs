using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneCustomerPreviewFormInput
{
    public int? UserId { get; set; }

    [Required(ErrorMessage = "Customer full name is required.")]
    [StringLength(120, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 120 characters.")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(160, ErrorMessage = "Email must be 160 characters or fewer.")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone number is required.")]
    [StringLength(30, MinimumLength = 7, ErrorMessage = "Enter a valid phone number.")]
    public string Phone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Status is required.")]
    public string Status { get; set; } = "Active";
}

public sealed class ZoneUsersViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneScopeError { get; init; }
    public string? UsersError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("User Management");
    public DataTableViewModel UsersTable { get; init; } = new();
    public int TotalCount { get; init; }
    public string? Search { get; init; }
    public string? SortBy { get; init; }
    public string? SortDir { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 10;
    public bool HasActiveFilters { get; init; }
    public string ResetUrl { get; init; } = "#";
    public IReadOnlyList<SelectOptionViewModel> PageSizeOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> StatusOptions { get; init; } = [];
    public ZoneCustomerPreviewFormInput FormInput { get; init; } = new();
    public IReadOnlyDictionary<string, string> FormErrors { get; init; } = new Dictionary<string, string>();
    public bool OpenFormModal { get; init; }
    public string FormMode { get; init; } = "add";
    public string? PreviewNotice { get; init; }
}
