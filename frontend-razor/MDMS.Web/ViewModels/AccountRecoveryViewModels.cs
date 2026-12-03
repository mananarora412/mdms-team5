using System.ComponentModel.DataAnnotations;

namespace MDMS.Web.ViewModels;

public sealed class ForgotPasswordViewModel
{
    [Required(ErrorMessage = "Email address is required.")]
    [RegularExpression(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", ErrorMessage = "Please enter a valid email address.")]
    [Display(Name = "Email address")]
    public string Email { get; set; } = string.Empty;
}

public sealed class CheckEmailViewModel
{
    public string? Email { get; init; }
}

public sealed class ResetPasswordViewModel
{
    public string Token { get; set; } = "sample-token";

    [Required(ErrorMessage = "New password is required.")]
    [MinLength(8, ErrorMessage = "Password must be at least 8 characters long.")]
    [DataType(DataType.Password)]
    [Display(Name = "New password")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "Confirm password is required.")]
    [Compare(nameof(NewPassword), ErrorMessage = "Passwords do not match.")]
    [DataType(DataType.Password)]
    [Display(Name = "Confirm password")]
    public string ConfirmPassword { get; set; } = string.Empty;
}

public sealed record UtilityPageViewModel(
    string Eyebrow,
    string Title,
    string Description,
    string Icon,
    string IconTone = "neutral",
    string? EyebrowTone = null,
    bool ShowBackButton = false,
    bool ShowReloadButton = false,
    string PrimaryActionLabel = "Back to Login",
    string PrimaryActionUrl = "/login");
