using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public sealed class ProfileController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor) : Controller
{
    private static readonly CultureInfo IndianCulture = CultureInfo.GetCultureInfo("en-IN");
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet("/profile")]
    [HttpGet("/Profile/Index")]
    public async Task<IActionResult> Index(
        string? tab = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";
        var activeTab = NormalizeTab(tab);

        if (currentUserAccessor.UserId is not int userId)
        {
            return Challenge();
        }

        var (identity, prefsResult, loadError) = await LoadIdentityAndPreferencesAsync(userId, cancellationToken);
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
        [Bind(Prefix = "ProfileForm")] ProfileDetailsFormModel profileForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";

        if (currentUserAccessor.UserId is not int userId)
        {
            return Challenge();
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
        [Bind(Prefix = "SecurityForm")] ProfileSecurityFormModel securityForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";

        if (currentUserAccessor.UserId is not int userId)
        {
            return Challenge();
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
        [Bind(Prefix = "NotificationsForm")] ProfileNotificationsFormModel notificationsForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";

        if (currentUserAccessor.UserId is not int userId)
        {
            return Challenge();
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
        var authUser = currentUserAccessor.GetCurrentUser();
        var navigation = RoleNavigationCatalog.Create(authUser, "profile")
            ?? RoleNavigationCatalog.Create(identity, "profile");
        ViewData["RoleNavigation"] = navigation;

        var (roleDescription, idLabel) = identity.Role switch
        {
            MdmsRoles.Consumer => ("These details are linked to your customer account.", "Customer ID"),
            MdmsRoles.ZoneAdmin => ("These details are linked to your zone administrator account.", "Admin ID"),
            MdmsRoles.EnterpriseAdmin => ("These details are linked to your enterprise administrator account.", "Enterprise ID"),
            _ => ("These details are linked to your MDMS account.", "Account ID"),
        };

        var backUrl = identity.Role switch
        {
            MdmsRoles.EnterpriseAdmin => Url.Action("Dashboard", "Enterprise") ?? "/Enterprise/Dashboard",
            MdmsRoles.ZoneAdmin => Url.Action("Dashboard", "Zone") ?? "/Zone/Dashboard",
            MdmsRoles.Consumer => Url.Action("Dashboard", "EndUser") ?? "/user/dashboard",
            _ => "/",
        };

        var tabs = new TabsViewModel(
            "Profile settings sections",
            [
                new("profile", "Profile", BuildProfileUrl("profile"), activeTab == "profile"),
                new("security", "Security", BuildProfileUrl("security"), activeTab == "security"),
                new("notifications", "Notifications", BuildProfileUrl("notifications"), activeTab == "notifications"),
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
            ZoneDisplay = !string.IsNullOrWhiteSpace(authUser?.ZoneName)
                ? authUser.ZoneName
                : identity.ZoneId is int zoneId ? $"Zone {zoneId}" : "All zones",
            BackToRoleUrl = backUrl,
            Header = header,
            Tabs = tabs,
            ProfileForm = resolvedProfileForm,
            SecurityForm = securityForm ?? new ProfileSecurityFormModel(),
            NotificationsForm = resolvedNotificationsForm,
            ValidationSuccessMessage = validationSuccessMessage,
        };
    }

    private string BuildProfileUrl(string tab)
        => Url.Action("Index", "Profile", new { tab }) ?? $"/profile?tab={tab}";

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
