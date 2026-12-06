using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneCustomerPreviewFormInput
{
    public int? UserId { get; set; }

    [Required(ErrorMessage = "Customer full name is required.")]
    [StringLength(150, MinimumLength = 2, ErrorMessage = "Full name must be between 2 and 150 characters.")]
    public string FullName { get; set; } = string.Empty;

    [EmailAddress(ErrorMessage = "Enter a valid email address.")]
    [StringLength(150, ErrorMessage = "Email must be 150 characters or fewer.")]
    public string Email { get; set; } = string.Empty;

    [StringLength(15, ErrorMessage = "Phone number cannot exceed 15 characters.")]
    public string? Phone { get; set; }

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
    public string? FormErrorMessage { get; init; }
    public string? StatusMessage { get; init; }
    public string? WarningMessage { get; init; }
    public string? ErrorMessage { get; init; }
    public bool OpenImportModal { get; init; }
    public CustomerImportPreviewApiResponse? ImportPreview { get; init; }
    public string? ImportPreviewPayloadJson { get; init; }
    public string? ImportErrorMessage { get; init; }
}
