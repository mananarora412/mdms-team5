using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class ProfileController(IMdmsApiClient apiClient) : Controller
{
    private static readonly CultureInfo IndianCulture = CultureInfo.GetCultureInfo("en-IN");
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet("/profile")]
    [HttpGet("/Profile/Index")]
    public async Task<IActionResult> Index(
        int? userId,
        string? tab = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";
        var activeTab = NormalizeTab(tab);

        if (userId is null or <= 0)
        {
            return View(new SharedProfileViewModel
            {
                ActiveTab = activeTab,
                ErrorMessage = "Select a demo identity first to preview its shared profile.",
            });
        }

        var (identity, prefsResult, loadError) = await LoadIdentityAndPreferencesAsync(userId.Value, cancellationToken);
        if (identity is null)
        {
            return View(new SharedProfileViewModel
            {
                ActiveTab = activeTab,
                ErrorMessage = loadError ?? "The requested profile could not be loaded.",
            });
        }

        return View(BuildViewModel(
            identity,
            activeTab,
            prefsResult,
            profileForm: new ProfileDetailsFormModel
            {
                FullName = identity.FullName,
                Email = identity.Email,
                Phone = identity.Phone ?? string.Empty,
            }));
    }

    [HttpPost("/profile/validate-profile")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateProfile(
        int userId,
        [Bind(Prefix = "ProfileForm")] ProfileDetailsFormModel profileForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";

        if (userId <= 0)
        {
            return View("Index", new SharedProfileViewModel
            {
                ActiveTab = "profile",
                ErrorMessage = "Select a demo identity first to preview its shared profile.",
            });
        }

        profileForm.FullName = profileForm.FullName?.Trim() ?? string.Empty;
        profileForm.Email = profileForm.Email?.Trim() ?? string.Empty;
        profileForm.Phone = profileForm.Phone?.Trim() ?? string.Empty;

        ModelState.Clear();
        TryValidateModel(profileForm, nameof(SharedProfileViewModel.ProfileForm));

        var (identity, prefsResult, loadError) = await LoadIdentityAndPreferencesAsync(userId, cancellationToken);
        if (identity is null)
        {
            return View("Index", new SharedProfileViewModel
            {
                ActiveTab = "profile",
                ErrorMessage = loadError ?? "The requested profile could not be loaded.",
            });
        }

        var successMessage = ModelState.IsValid
            ? "Profile details validated. Changes are not saved in Phase 1."
            : null;

        return View("Index", BuildViewModel(
            identity,
            "profile",
            prefsResult,
            profileForm: profileForm,
            validationSuccessMessage: successMessage));
    }

    [HttpPost("/profile/validate-security")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateSecurity(
        int userId,
        [Bind(Prefix = "SecurityForm")] ProfileSecurityFormModel securityForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";

        if (userId <= 0)
        {
            return View("Index", new SharedProfileViewModel
            {
                ActiveTab = "security",
                ErrorMessage = "Select a demo identity first to preview its shared profile.",
            });
        }

        var isValid = ModelState.IsValid;
        var (identity, prefsResult, loadError) = await LoadIdentityAndPreferencesAsync(userId, cancellationToken);
        if (identity is null)
        {
            return View("Index", new SharedProfileViewModel
            {
                ActiveTab = "security",
                ErrorMessage = loadError ?? "The requested profile could not be loaded.",
            });
        }

        var successMessage = isValid
            ? "Password fields validated. Password changes are not saved in Phase 1."
            : null;

        return View("Index", BuildViewModel(
            identity,
            "security",
            prefsResult,
            securityForm: new ProfileSecurityFormModel(),
            validationSuccessMessage: successMessage));
    }

    [HttpPost("/profile/validate-notifications")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateNotifications(
        int userId,
        [Bind(Prefix = "NotificationsForm")] ProfileNotificationsFormModel notificationsForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";

        if (userId <= 0)
        {
            return View("Index", new SharedProfileViewModel
            {
                ActiveTab = "notifications",
                ErrorMessage = "Select a demo identity first to preview its shared profile.",
            });
        }

        var (identity, prefsResult, loadError) = await LoadIdentityAndPreferencesAsync(userId, cancellationToken);
        if (identity is null)
        {
            return View("Index", new SharedProfileViewModel
            {
                ActiveTab = "notifications",
                ErrorMessage = loadError ?? "The requested profile could not be loaded.",
            });
        }

        var updatedLabel = FormatIstDateTime(prefsResult.Value?.UpdatedAt);
        var preservedForm = new ProfileNotificationsFormModel
        {
            EmailNotifications = notificationsForm.EmailNotifications,
            SmsNotifications = notificationsForm.SmsNotifications,
            LastUpdatedLabel = updatedLabel,
        };

        return View("Index", BuildViewModel(
            identity,
            "notifications",
            prefsResult,
            notificationsForm: preservedForm,
            validationSuccessMessage: "Notification preferences validated. Changes are not saved in Phase 1."));
    }

    private async Task<(UserApiResponse? Identity, ApiReadResult<UserNotificationPreferenceApiResponse> PrefsResult, string? ErrorMessage)>
        LoadIdentityAndPreferencesAsync(int userId, CancellationToken cancellationToken)
    {
        var userTask = apiClient.GetUserAsync(userId, cancellationToken);
        var prefsTask = apiClient.GetUserNotificationPreferencesAsync(userId, cancellationToken);
        await Task.WhenAll(userTask, prefsTask);

        var userResult = await userTask;
        var prefsResult = await prefsTask;

        return (userResult.Value, prefsResult, userResult.ErrorMessage);
    }

    private SharedProfileViewModel BuildViewModel(
        UserApiResponse identity,
        string activeTab,
        ApiReadResult<UserNotificationPreferenceApiResponse> prefsResult,
        ProfileDetailsFormModel? profileForm = null,
        ProfileSecurityFormModel? securityForm = null,
        ProfileNotificationsFormModel? notificationsForm = null,
        string? validationSuccessMessage = null)
    {
        var navigation = RoleNavigationCatalog.Create(identity, "profile");
        ViewData["DemoUserId"] = identity.UserId;
        ViewData["RoleNavigation"] = navigation;

        var (roleDescription, idLabel) = identity.Role switch
        {
            "Consumer" => ("These details are linked to your customer account.", "Customer ID"),
            "ZoneAdmin" => ("These details are linked to your zone administrator account.", "Admin ID"),
            "EnterpriseAdmin" => ("These details are linked to your enterprise administrator account.", "Enterprise ID"),
            _ => ("These details are linked to your MDMS account.", "Account ID"),
        };

        var backUrl = string.Equals(identity.Role, "Consumer", StringComparison.OrdinalIgnoreCase)
            ? Url.Action("Dashboard", "EndUserDashboard", new { userId = identity.UserId }) ?? $"/user/dashboard?userId={identity.UserId}"
            : Url.Action("RolePreview", "Home", new { userId = identity.UserId, page = "dashboard" }) ?? "/";

        var tabs = new TabsViewModel(
            "Profile settings sections",
            [
                new("profile", "Profile", BuildProfileUrl(identity.UserId, "profile"), activeTab == "profile"),
                new("security", "Security", BuildProfileUrl(identity.UserId, "security"), activeTab == "security"),
                new("notifications", "Notifications", BuildProfileUrl(identity.UserId, "notifications"), activeTab == "notifications"),
            ]);

        var header = new PageHeaderViewModel(
            Title: "Profile & settings",
            Subtitle: "Review your account details, security and notification preferences.",
            Eyebrow: $"{navigation?.RoleLabel ?? identity.Role} · Shared page",
            ActionLabel: "Back to dashboard",
            ActionUrl: backUrl);

        var resolvedProfileForm = profileForm ?? new ProfileDetailsFormModel
        {
            FullName = identity.FullName,
            Email = identity.Email,
            Phone = identity.Phone ?? string.Empty,
        };

        var resolvedNotificationsForm = notificationsForm ?? new ProfileNotificationsFormModel
        {
            EmailNotifications = prefsResult.Value?.EmailNotifications ?? true,
            SmsNotifications = prefsResult.Value?.SmsNotifications ?? false,
            LastUpdatedLabel = FormatIstDateTime(prefsResult.Value?.UpdatedAt),
        };

        return new SharedProfileViewModel
        {
            Identity = identity,
            PreferencesErrorMessage = prefsResult.IsSuccess ? null : prefsResult.ErrorMessage,
            ActiveTab = activeTab,
            RoleAccountDescription = roleDescription,
            RoleIdLabel = idLabel,
            ZoneDisplay = identity.ZoneId is int zoneId ? $"Zone {zoneId}" : "All zones",
            BackToRoleUrl = backUrl,
            Header = header,
            Tabs = tabs,
            ProfileForm = resolvedProfileForm,
            SecurityForm = securityForm ?? new ProfileSecurityFormModel(),
            NotificationsForm = resolvedNotificationsForm,
            ValidationSuccessMessage = validationSuccessMessage,
        };
    }

    private string BuildProfileUrl(int userId, string tab)
        => Url.Action("Index", "Profile", new { userId, tab }) ?? $"/profile?userId={userId}&tab={tab}";

    private static string NormalizeTab(string? tab) =>
        tab?.Trim().ToLowerInvariant() switch
        {
            "security" => "security",
            "notifications" => "notifications",
            _ => "profile",
        };

    private static string? FormatIstDateTime(DateTime? utcTime)
    {
        if (utcTime is null)
        {
            return null;
        }

        var normalizedUtc = utcTime.Value.Kind == DateTimeKind.Utc
            ? utcTime.Value
            : DateTime.SpecifyKind(utcTime.Value, DateTimeKind.Utc);
        var istTime = TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, IstTimeZone);
        return istTime.ToString("dd MMM yyyy, hh:mm tt", IndianCulture);
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
    }
}
