using System.ComponentModel.DataAnnotations;

namespace MDMS.Web.ViewModels;

public sealed class LoginViewModel
{
    [Required(ErrorMessage = "Email address is required.")]
    [RegularExpression(@"^[^\s@]+@[^\s@]+\.[^\s@]+$", ErrorMessage = "Please enter a valid email address.")]
    [Display(Name = "Email address")]
    public string Email { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password is required.")]
    [MinLength(6, ErrorMessage = "Password must be at least 6 characters.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = string.Empty;

    [Display(Name = "Remember me for 30 days")]
    public bool RememberMe { get; set; }

    public IReadOnlyList<LoginRoleLinkViewModel> RoleLinks { get; set; } = [];
}

public sealed record LoginRoleLinkViewModel(
    string Label,
    string Description,
    string Icon,
    string Url);
