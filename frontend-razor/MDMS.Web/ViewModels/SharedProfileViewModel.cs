using System.ComponentModel.DataAnnotations;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.ViewModels;

public sealed class SharedProfileViewModel
{
    public UserProfileApiResponse? Identity { get; init; }

    public string? ErrorMessage { get; init; }

    public string? PreferencesErrorMessage { get; init; }

    public bool PreferencesAvailable { get; init; }

    public string? ActionErrorMessage { get; init; }

    public string ActiveTab { get; init; } = "profile";

    public string RoleAccountDescription { get; init; } = "These details are linked to your MDMS account.";

    public string RoleIdLabel { get; init; } = "Account ID";

    public string? ZoneDisplay { get; init; }

    public string BackToRoleUrl { get; init; } = "/";

    public PageHeaderViewModel Header { get; init; } = new(
        "Profile & settings",
        "Review your account details, security and notification preferences.",
        "Shared page");

    public TabsViewModel? Tabs { get; init; }

    public ProfileDetailsFormModel ProfileForm { get; init; } = new();

    public ProfileSecurityFormModel SecurityForm { get; init; } = new();

    public ProfileNotificationsFormModel NotificationsForm { get; init; } = new();

    public string? SuccessMessage { get; init; }
}

public sealed class ProfileDetailsFormModel : IValidatableObject
{
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(120, ErrorMessage = "Full name cannot exceed 120 characters.")]
    [Display(Name = "Full name")]
    public string FullName { get; set; } = string.Empty;

    [Required(ErrorMessage = "Email address is required.")]
    [RegularExpression(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", ErrorMessage = "Please enter a valid email address.")]
    [Display(Name = "Email address")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Phone number is required.")]
    [RegularExpression(@"^\+?[0-9() -]{10,20}$", ErrorMessage = "Enter a valid phone number (10 digits, or +91 followed by 10 digits).")]
    [Display(Name = "Phone number")]
    public string Phone { get; set; } = string.Empty;

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        var trimmed = Phone?.Trim() ?? string.Empty;
        if (string.IsNullOrEmpty(trimmed))
        {
            yield break;
        }

        var digitCount = trimmed.Count(char.IsDigit);
        if (trimmed.StartsWith("+91", StringComparison.Ordinal))
        {
            if (digitCount != 12)
            {
                yield return new ValidationResult(
                    "Phone numbers starting with +91 must have 10 digits after +91.",
                    [nameof(Phone)]);
            }
        }
        else if (digitCount < 10 || digitCount > 15)
        {
            yield return new ValidationResult(
                "Enter a valid phone number with 10 to 15 digits.",
                [nameof(Phone)]);
        }
    }
}

public sealed class ProfileSecurityFormModel
{
    [Required(ErrorMessage = "Current password is required.")]
    [DataType(DataType.Password)]
    [Display(Name = "Current password")]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "New password is required.")]
    [MinLength(8, ErrorMessage = "New password must be at least 8 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm new password is required.")]
    [Compare(nameof(NewPassword), ErrorMessage = "New password and confirmation do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm new password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed class ProfileNotificationsFormModel
{
    [Display(Name = "Email notifications")]
    public bool EmailNotifications { get; set; }

    [Display(Name = "SMS notifications")]
    public bool SmsNotifications { get; set; }

    public string? LastUpdatedLabel { get; init; }
}
