using System.Globalization;
using MDMS.Web;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace MDMS.Web.Controllers;

[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public sealed class ProfileController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor,
    IStringLocalizer<SharedResource> L) : Controller
{
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet("/profile")]
    [HttpGet("/Profile/Index")]
    public async Task<IActionResult> Index(string? tab = null, CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = L["Pages_ProfileSettings"].Value;
        if (currentUserAccessor.UserId is null) return Challenge();

        var activeTab = NormalizeTab(tab);
        var (profile, preferences, error) = await LoadProfileAsync(cancellationToken);
        if (profile is null)
        {
            return View(new SharedProfileViewModel
            {
                ActiveTab = activeTab,
                ErrorMessage = error ?? L["Profile_LoadError"].Value,
            });
        }

        return View(BuildViewModel(
            profile,
            activeTab,
            preferences,
            profileForm: new ProfileDetailsFormModel
            {
                FullName = profile.FullName,
                Email = profile.Email,
                Phone = profile.Phone ?? string.Empty,
            },
            successMessage: TempData["ProfileSuccess"] as string));
    }

    [HttpPost("/profile/save")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveProfile(
        [Bind(Prefix = "ProfileForm")] ProfileDetailsFormModel profileForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";
        if (currentUserAccessor.UserId is null) return Challenge();

        profileForm.FullName = profileForm.FullName?.Trim() ?? string.Empty;
        profileForm.Email = profileForm.Email?.Trim() ?? string.Empty;
        profileForm.Phone = profileForm.Phone?.Trim() ?? string.Empty;
        ModelState.Clear();
        TryValidateModel(profileForm, nameof(SharedProfileViewModel.ProfileForm));

        var (profile, preferences, loadError) = await LoadProfileAsync(cancellationToken);
        if (profile is null) return ProfileLoadError("profile", loadError);
        if (!ModelState.IsValid)
        {
            return View("Index", BuildViewModel(profile, "profile", preferences, profileForm: profileForm));
        }

        var result = await apiClient.UpdateMyProfileAsync(
            new UpdateProfileApiRequest(profileForm.FullName, profileForm.Email, profileForm.Phone),
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            ApplyApiErrorsToModelState(result, "ProfileForm");
            return View("Index", BuildViewModel(
                profile,
                "profile",
                preferences,
                profileForm: profileForm,
                actionErrorMessage: result.ErrorMessage));
        }

        TempData["ProfileSuccess"] = L["Profile_DetailsSaved"].Value;
        return RedirectToAction(nameof(Index), new { tab = "profile" });
    }

    [HttpPost("/profile/change-password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(
        [Bind(Prefix = "SecurityForm")] ProfileSecurityFormModel securityForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";
        if (currentUserAccessor.UserId is null) return Challenge();

        ModelState.Clear();
        TryValidateModel(securityForm, nameof(SharedProfileViewModel.SecurityForm));

        var (profile, preferences, loadError) = await LoadProfileAsync(cancellationToken);
        if (profile is null) return ProfileLoadError("security", loadError);
        if (!ModelState.IsValid)
        {
            ClearPasswordFields(securityForm);
            return View("Index", BuildViewModel(profile, "security", preferences, securityForm: securityForm));
        }

        var result = await apiClient.ChangeMyPasswordAsync(
            new ChangePasswordApiRequest(
                securityForm.CurrentPassword,
                securityForm.NewPassword,
                securityForm.ConfirmPassword),
            cancellationToken);
        ClearPasswordFields(securityForm);
        if (!result.IsSuccess || result.Value is null)
        {
            ApplyApiErrorsToModelState(result, "SecurityForm");
            return View("Index", BuildViewModel(
                profile,
                "security",
                preferences,
                securityForm: securityForm,
                actionErrorMessage: result.ErrorMessage));
        }

        var existingTicket = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        var rememberMe = existingTicket.Properties?.IsPersistent ?? false;
        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            MdmsAuthTicketHelper.BuildPrincipal(result.Value.User),
            MdmsAuthTicketHelper.BuildProperties(result.Value.AccessToken, result.Value.ExpiresAtUtc, rememberMe));

        TempData["ProfileSuccess"] = result.Value.Message;
        return RedirectToAction(nameof(Index), new { tab = "security" });
    }

    [HttpPost("/profile/save-notifications")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveNotifications(
        [Bind(Prefix = "NotificationsForm")] ProfileNotificationsFormModel notificationsForm,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Profile & Settings";
        if (currentUserAccessor.UserId is null) return Challenge();

        var (profile, preferences, loadError) = await LoadProfileAsync(cancellationToken);
        if (profile is null) return ProfileLoadError("notifications", loadError);
        if (!preferences.IsSuccess || preferences.Value is null)
        {
            return View("Index", BuildViewModel(
                profile,
                "notifications",
                preferences,
                notificationsForm: notificationsForm,
                actionErrorMessage: preferences.ErrorMessage ?? L["Profile_PrefsNotLoadedSaveError"].Value));
        }

        var result = await apiClient.UpdateMyNotificationPreferencesAsync(
            new UpdateNotificationPreferenceApiRequest(
                notificationsForm.EmailNotifications,
                notificationsForm.SmsNotifications),
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            ApplyApiErrorsToModelState(result, "NotificationsForm");
            return View("Index", BuildViewModel(
                profile,
                "notifications",
                preferences,
                notificationsForm: notificationsForm,
                actionErrorMessage: result.ErrorMessage));
        }

        TempData["ProfileSuccess"] = L["Profile_PrefsSaved"].Value;
        return RedirectToAction(nameof(Index), new { tab = "notifications" });
    }

    [HttpPost("/profile/preferences")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdatePreferences(
        [FromBody] UpdateUserUiPreferencesApiRequest request,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Unauthorized(new { redirectUrl = "/session-expired" });
        }

        var result = await apiClient.UpdateMyUiPreferencesAsync(request, cancellationToken);
        if (result.IsUnauthorized)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return Unauthorized(new { redirectUrl = "/session-expired" });
        }

        if (!result.IsSuccess || result.Value is null)
        {
            return BadRequest(new { message = result.ErrorMessage ?? L["Profile_SavePrefsError"].Value });
        }

        if (!string.IsNullOrWhiteSpace(request.PreferredLanguage))
        {
            var culture = string.Equals(result.Value.EffectiveLanguage, "KN", StringComparison.OrdinalIgnoreCase)
                ? "kn"
                : string.Equals(result.Value.EffectiveLanguage, "HI", StringComparison.OrdinalIgnoreCase)
                    ? "hi"
                    : "en";
            Response.Cookies.Append(
                "MDMS.Culture",
                CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(culture)),
                new CookieOptions
                {
                    HttpOnly = false,
                    IsEssential = true,
                    SameSite = SameSiteMode.Lax,
                    Path = "/",
                });
        }

        return Ok(result.Value);
    }

    private IActionResult ProfileLoadError(string tab, string? error)
        => View("Index", new SharedProfileViewModel
        {
            ActiveTab = tab,
            ErrorMessage = error ?? L["Profile_LoadError"].Value,
        });

    private async Task<(UserProfileApiResponse? Profile, ApiReadResult<UserNotificationPreferenceApiResponse> Preferences, string? Error)>
        LoadProfileAsync(CancellationToken cancellationToken)
    {
        var profileTask = apiClient.GetMyProfileAsync(cancellationToken);
        var preferencesTask = apiClient.GetMyNotificationPreferencesAsync(cancellationToken);
        await Task.WhenAll(profileTask, preferencesTask);
        var profile = await profileTask;
        var preferences = await preferencesTask;
        return (profile.Value, preferences, profile.ErrorMessage);
    }

    private SharedProfileViewModel BuildViewModel(
        UserProfileApiResponse identity,
        string activeTab,
        ApiReadResult<UserNotificationPreferenceApiResponse> preferences,
        ProfileDetailsFormModel? profileForm = null,
        ProfileSecurityFormModel? securityForm = null,
        ProfileNotificationsFormModel? notificationsForm = null,
        string? successMessage = null,
        string? actionErrorMessage = null)
    {
        var authUser = currentUserAccessor.GetCurrentUser();
        var navigation = RoleNavigationCatalog.Create(authUser, "profile");
        ViewData["RoleNavigation"] = navigation;

        var (roleDescription, idLabel) = identity.Role switch
        {
            MdmsRoles.Consumer => (L["Profile_RoleDescConsumer"].Value, L["Profile_IdConsumer"].Value),
            MdmsRoles.ZoneAdmin => (L["Profile_RoleDescZoneAdmin"].Value, L["Profile_IdZoneAdmin"].Value),
            MdmsRoles.EnterpriseAdmin => (L["Profile_RoleDescEnterprise"].Value, L["Profile_IdEnterprise"].Value),
            _ => (L["Profile_RoleDescDefault"].Value, L["Profile_IdDefault"].Value),
        };

        var backUrl = identity.Role switch
        {
            MdmsRoles.EnterpriseAdmin => Url.Action("Dashboard", "Enterprise") ?? "/Enterprise/Dashboard",
            MdmsRoles.ZoneAdmin => Url.Action("Dashboard", "Zone") ?? "/Zone/Dashboard",
            MdmsRoles.Consumer => Url.Action("Dashboard", "EndUser") ?? "/user/dashboard",
            _ => "/",
        };
        var tabs = new TabsViewModel(L["Profile_SectionsAria"].Value,
        [
            new("profile", L["Profile_TabProfile"].Value, BuildProfileUrl("profile"), activeTab == "profile"),
            new("security", L["Profile_TabSecurity"].Value, BuildProfileUrl("security"), activeTab == "security"),
            new("notifications", L["Profile_TabNotifications"].Value, BuildProfileUrl("notifications"), activeTab == "notifications"),
        ]);
        var header = new PageHeaderViewModel(
            L["Pages_ProfileSettings"].Value,
            L["Profile_Subtitle"].Value,
            $"{navigation?.RoleLabel ?? identity.Role} · {L["Profile_SharedPageEyebrow"].Value}",
            L["Common_BackToDashboard"].Value,
            backUrl);

        return new SharedProfileViewModel
        {
            Identity = identity,
            PreferencesErrorMessage = preferences.IsSuccess ? null : preferences.ErrorMessage,
            PreferencesAvailable = preferences.IsSuccess && preferences.Value is not null,
            ActiveTab = activeTab,
            RoleAccountDescription = roleDescription,
            RoleIdLabel = idLabel,
            ZoneDisplay = !string.IsNullOrWhiteSpace(authUser?.ZoneName)
                ? authUser.ZoneName
                : identity.ZoneId is int zoneId ? L["Common_ZoneNumber", zoneId].Value : L["Common_AllZones"].Value,
            BackToRoleUrl = backUrl,
            Header = header,
            Tabs = tabs,
            ProfileForm = profileForm ?? new ProfileDetailsFormModel
            {
                FullName = identity.FullName,
                Email = identity.Email,
                Phone = identity.Phone ?? string.Empty,
            },
            SecurityForm = securityForm ?? new ProfileSecurityFormModel(),
            NotificationsForm = notificationsForm ?? new ProfileNotificationsFormModel
            {
                EmailNotifications = preferences.Value?.EmailNotifications ?? true,
                SmsNotifications = preferences.Value?.SmsNotifications ?? false,
                LastUpdatedLabel = FormatIstDateTime(preferences.Value?.UpdatedAt),
            },
            SuccessMessage = successMessage,
            ActionErrorMessage = actionErrorMessage,
        };
    }

    private void ApplyApiErrorsToModelState<T>(ApiReadResult<T> result, string prefix)
    {
        if (result.ValidationErrors is { Count: > 0 })
        {
            foreach (var (field, messages) in result.ValidationErrors)
            {
                var fieldName = field.Split('.').Last();
                ModelState.AddModelError($"{prefix}.{fieldName}", messages.FirstOrDefault() ?? L["Common_CheckValue"].Value);
            }
        }
        else if (result.ErrorCode == "duplicate_email")
        {
            ModelState.AddModelError("ProfileForm.Email", result.ErrorMessage ?? L["Profile_DuplicateEmail"].Value);
        }
        else if (result.ErrorCode == "invalid_current_password")
        {
            ModelState.AddModelError("SecurityForm.CurrentPassword", result.ErrorMessage ?? L["Profile_InvalidCurrentPassword"].Value);
        }
        else if (result.ErrorCode == "password_policy_violation")
        {
            ModelState.AddModelError("SecurityForm.NewPassword", result.ErrorMessage ?? L["Profile_PasswordPolicyViolation"].Value);
        }
        else if (!string.IsNullOrWhiteSpace(result.ErrorMessage))
        {
            ModelState.AddModelError(string.Empty, result.ErrorMessage);
        }
    }

    private static void ClearPasswordFields(ProfileSecurityFormModel form)
    {
        form.CurrentPassword = string.Empty;
        form.NewPassword = string.Empty;
        form.ConfirmPassword = string.Empty;
    }

    private string BuildProfileUrl(string tab)
        => Url.Action(nameof(Index), "Profile", new { tab }) ?? $"/profile?tab={tab}";

    private static string NormalizeTab(string? tab) =>
        tab?.Trim().ToLowerInvariant() switch
        {
            "security" => "security",
            "notifications" => "notifications",
            _ => "profile",
        };

    private static string? FormatIstDateTime(DateTime? utcTime)
    {
        if (utcTime is null) return null;
        var normalizedUtc = utcTime.Value.Kind == DateTimeKind.Utc
            ? utcTime.Value
            : DateTime.SpecifyKind(utcTime.Value, DateTimeKind.Utc);
        return TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, IstTimeZone)
            .ToString("dd MMM yyyy, hh:mm tt", CultureInfo.CurrentCulture);
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
        }

        return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
    }
}
