using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class EnterpriseSettingsFormInput
{
    public int SettingId { get; set; }

    [Required(ErrorMessage = "Meter data retention period is required.")]
    [Range(1, 3650, ErrorMessage = "Data retention must be between 1 and 3,650 days.")]
    public int? DataRetentionPeriod { get; set; }

    [Required(ErrorMessage = "Auto-logout timer is required.")]
    [Range(5, 1440, ErrorMessage = "Auto-logout timer must be between 5 and 1,440 minutes.")]
    public int? AutoLogoutTimer { get; set; }

    [Required(ErrorMessage = "Audit-log retention period is required.")]
    [Range(1, 3650, ErrorMessage = "Audit log retention must be between 1 and 3,650 days.")]
    public int? AuditLogRetention { get; set; }

    [Required(ErrorMessage = "Time zone is required.")]
    [StringLength(100, ErrorMessage = "Time zone cannot exceed 100 characters.")]
    public string TimeZone { get; set; } = string.Empty;

    [Required(ErrorMessage = "Default language is required.")]
    [StringLength(50, ErrorMessage = "Default language cannot exceed 50 characters.")]
    public string DefaultLanguage { get; set; } = string.Empty;

    [Required(ErrorMessage = "Currency is required.")]
    [StringLength(10, ErrorMessage = "Currency cannot exceed 10 characters.")]
    public string Currency { get; set; } = string.Empty;

    public bool EmailNotifications { get; set; }

    public bool SmsNotifications { get; set; }
}

public sealed class RolePermissionFormItem
{
    public string RoleName { get; set; } = string.Empty;
    public string PermissionKey { get; set; } = string.Empty;
    public bool IsGranted { get; set; }
}

public sealed class EnterpriseSettingsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? SettingsError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Enterprise Settings");

    public IReadOnlyList<StatCardViewModel> SummaryCards { get; init; } = [];
    public EnterpriseSettingsFormInput FormInput { get; init; } = new();
    public IReadOnlyDictionary<string, string> FormErrors { get; init; } = new Dictionary<string, string>();
    public string? ValidationErrorSummary { get; init; }
    public string? SuccessMessage { get; init; }
    public string? SaveErrorMessage { get; init; }
    public string ResetUrl { get; init; } = string.Empty;

    public IReadOnlyList<SelectOptionViewModel> TimeZoneOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> LanguageOptions { get; init; } = [];
    public IReadOnlyList<SelectOptionViewModel> CurrencyOptions { get; init; } = [];
    public string TariffMode { get; init; } = "Slab";
    public decimal FixedTariffRate { get; init; } = 5m;
    public DateTime? LastRetentionRunAtUtc { get; init; }
    public string? LastRetentionSummary { get; init; }
    public RolePermissionMatrixApiResponse? PermissionMatrix { get; init; }
    public string? PermissionError { get; init; }
    public string? TariffError { get; init; }
}
