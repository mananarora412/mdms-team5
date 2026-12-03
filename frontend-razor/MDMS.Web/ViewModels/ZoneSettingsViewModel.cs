using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class ZoneSettingsPreviewFormInput
{
    [Required(ErrorMessage = "High consumption threshold is required.")]
    [Range(0.1, 10000, ErrorMessage = "High consumption threshold must be between 0.1 and 10,000 kWh.")]
    public decimal? HighConsumptionThreshold { get; set; }

    [Required(ErrorMessage = "Low consumption threshold is required.")]
    [Range(0, 10000, ErrorMessage = "Low consumption threshold must be between 0 and 10,000 kWh.")]
    public decimal? LowConsumptionThreshold { get; set; }

    [Required(ErrorMessage = "Abnormal reading frequency is required.")]
    [Range(1, 100, ErrorMessage = "Abnormal reading frequency must be between 1 and 100 readings/hour.")]
    public int? AbnormalReadingFrequency { get; set; }

    [Required(ErrorMessage = "Inactive-meter duration is required.")]
    [Range(1, 10080, ErrorMessage = "Inactive-meter duration must be between 1 and 10,080 minutes.")]
    public int? InactiveMeterDuration { get; set; }

    public bool EmailNotifications { get; set; }
    public bool SmsNotifications { get; set; }
}

public sealed class ZoneSettingsViewModel
{
    public UserApiResponse? Identity { get; init; }
    public string? IdentityError { get; init; }
    public string? ZoneScopeError { get; init; }
    public string? SettingsError { get; init; }
    public PageHeaderViewModel Header { get; init; } = new("Zone Settings");
    public string ZoneName { get; init; } = string.Empty;
    public string ZoneStatus { get; init; } = string.Empty;
    public string ResetUrl { get; init; } = "#";
    public ZoneSettingsPreviewFormInput FormInput { get; init; } = new();
    public IReadOnlyDictionary<string, string> FormErrors { get; init; } = new Dictionary<string, string>();
    public string? PreviewNotice { get; init; }
    public string? ValidationErrorSummary { get; init; }
}
