using MDMS.Web;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace MDMS.Web.Controllers;

[AllowAnonymous]
public sealed class AccountController(
    IAuthApiClient authApiClient,
    IMdmsApiClient mdmsApiClient,
    ICurrentUserAccessor currentUserAccessor,
    IStringLocalizer<SharedResource> L) : Controller
{
    [HttpGet("/login")]
    public IActionResult Login(string? returnUrl = null)
    {
        if (currentUserAccessor.IsAuthenticated)
        {
            return RedirectAfterSignIn(currentUserAccessor.Role, returnUrl);
        }

        return View(new LoginViewModel
        {
            ReturnUrl = Url.IsLocalUrl(returnUrl) ? returnUrl : null,
        });
    }

    [HttpPost("/login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(
        LoginViewModel model,
        CancellationToken cancellationToken = default)
    {
        model.Email = model.Email?.Trim() ?? string.Empty;

        if (!ModelState.IsValid)
        {
            model.Password = string.Empty;
            return View(model);
        }

        var result = await authApiClient.LoginAsync(
            new LoginApiRequest(model.Email, model.Password),
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            ApplyApiErrorsToModelState(result);
            model.Password = string.Empty;
            return View(model);
        }

        var loginResponse = result.Value;
        var user = loginResponse.User;

        if (!string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase) ||
            !MdmsRoles.IsValid(user.Role))
        {
            ModelState.AddModelError(string.Empty, L["Auth_AccountNotEligible"].Value);
            model.Password = string.Empty;
            return View(model);
        }

        var principal = MdmsAuthTicketHelper.BuildPrincipal(user);
        var properties = MdmsAuthTicketHelper.BuildProperties(loginResponse, model.RememberMe);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            properties);

        SetCultureCookie(user.PreferredLanguage);

        return RedirectAfterSignIn(user.Role, model.ReturnUrl);
    }

    [HttpPost("/logout")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken = default)
    {
        try
        {
            // The access token is stored only in the protected server-side cookie ticket.
            // Forward it to the backend logout endpoint without putting it in browser data.
            var accessToken = await HttpContext.GetTokenAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                "access_token");
            await authApiClient.LogoutAsync(accessToken, cancellationToken);
        }
        finally
        {
            // Local logout must complete even when the backend is unavailable.
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            SetCultureCookie("EN");
        }

        return RedirectToAction(nameof(Login));
    }

    [HttpPost("/session/activity")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RecordActivity(CancellationToken cancellationToken = default)
    {
        if (!currentUserAccessor.IsAuthenticated)
        {
            return Unauthorized(new { redirectUrl = "/session-expired" });
        }

        var result = await mdmsApiClient.RecordSessionActivityAsync(cancellationToken);
        if (result.IsUnauthorized)
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            SetCultureCookie("EN");
            return Unauthorized(new { redirectUrl = "/session-expired" });
        }

        if (!result.IsSuccess || result.Value is null)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = result.ErrorMessage });
        }

        return Ok(result.Value);
    }

    [AllowAnonymous]
    [HttpPost("/session/expire")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExpireSession()
    {
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        SetCultureCookie("EN");
        return Ok(new { redirectUrl = "/session-expired" });
    }

    private void SetCultureCookie(string? preferredLanguage)
    {
        var trimmed = preferredLanguage?.Trim();
        var culture = string.Equals(trimmed, "KN", StringComparison.OrdinalIgnoreCase)
            ? "kn"
            : string.Equals(trimmed, "HI", StringComparison.OrdinalIgnoreCase)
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

    [HttpGet("/forgot-password")]
    public IActionResult ForgotPassword()
        => View(new ForgotPasswordViewModel());

    [HttpPost("/forgot-password")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ForgotPassword(
        ForgotPasswordViewModel model,
        CancellationToken cancellationToken = default)
    {
        model.Email = model.Email?.Trim() ?? string.Empty;
        ModelState.Clear();

        if (!TryValidateModel(model))
        {
            return View(model);
        }

        var result = await authApiClient.ForgotPasswordAsync(
            new ForgotPasswordApiRequest(model.Email, "razor"),
            cancellationToken);

        if (!result.IsSuccess)
        {
            ApplyApiErrorsToModelState(result);
            return View(model);
        }

        TempData["ResetEmail"] = model.Email;
        return RedirectToAction(nameof(CheckEmail));
    }

    [HttpGet("/check-email")]
    public IActionResult CheckEmail()
        => View(new CheckEmailViewModel
        {
            Email = TempData["ResetEmail"] as string,
        });

    [HttpGet("/reset-password/{token?}")]
    public IActionResult ResetPassword(string? token)
        => View(new ResetPasswordViewModel
        {
            Token = string.IsNullOrWhiteSpace(token) ? string.Empty : token,
        });

    [HttpPost("/reset-password/{token?}")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResetPassword(
        ResetPasswordViewModel model,
        [FromQuery] string? mode = null,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            model.NewPassword = string.Empty;
            model.ConfirmPassword = string.Empty;
            return View(model);
        }

        var isSetupMode = string.Equals(mode?.Trim(), "setup", StringComparison.OrdinalIgnoreCase);
        var request = new ResetPasswordApiRequest(model.Token, model.NewPassword);
        var result = isSetupMode
            ? await authApiClient.SetupPasswordAsync(request, cancellationToken)
            : await authApiClient.ResetPasswordAsync(request, cancellationToken);

        if (!result.IsSuccess)
        {
            ApplyApiErrorsToModelState(result);
            model.NewPassword = string.Empty;
            model.ConfirmPassword = string.Empty;
            return View(model);
        }

        return RedirectToAction(nameof(PasswordUpdated));
    }

    [HttpGet("/password-updated")]
    public IActionResult PasswordUpdated()
        => View();

    private void ApplyApiErrorsToModelState<T>(ApiReadResult<T> result)
    {
        if (result.ValidationErrors is { Count: > 0 })
        {
            foreach (var (field, messages) in result.ValidationErrors)
            {
                var targetKey = field.Equals(nameof(LoginViewModel.Email), StringComparison.OrdinalIgnoreCase)
                    ? nameof(LoginViewModel.Email)
                    : field.Equals(nameof(LoginViewModel.Password), StringComparison.OrdinalIgnoreCase)
                        ? nameof(LoginViewModel.Password)
                        : field.Equals(nameof(ResetPasswordViewModel.NewPassword), StringComparison.OrdinalIgnoreCase)
                            ? nameof(ResetPasswordViewModel.NewPassword)
                            : string.Empty;

                foreach (var message in messages)
                {
                    ModelState.AddModelError(targetKey, message);
                }
            }

            return;
        }

        ModelState.AddModelError(
            string.Empty,
            result.ErrorMessage ?? L["Common_RequestFailed"].Value);
    }

    private IActionResult RedirectAfterSignIn(string? role, string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return LocalRedirect(returnUrl);
        }

        return role switch
        {
            MdmsRoles.EnterpriseAdmin => RedirectToAction("Dashboard", "Enterprise"),
            MdmsRoles.ZoneAdmin => RedirectToAction("Dashboard", "Zone"),
            MdmsRoles.Consumer => RedirectToAction("Dashboard", "EndUser"),
            _ => RedirectToAction(nameof(Login)),
        };
    }
}
