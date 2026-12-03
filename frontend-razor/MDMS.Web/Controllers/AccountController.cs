using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class AccountController(IMdmsApiClient apiClient) : Controller
{
    [HttpGet("/login")]
    public async Task<IActionResult> Login(CancellationToken cancellationToken)
    {
        var model = new LoginViewModel
        {
            RoleLinks = await BuildRoleLinksAsync(cancellationToken),
        };
        return View(model);
    }

    [HttpPost("/login")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model, CancellationToken cancellationToken)
    {
        if (!ModelState.IsValid)
        {
            model.Password = string.Empty;
            model.RoleLinks = await BuildRoleLinksAsync(cancellationToken);
            return View(model);
        }

        // Phase 1 UI prototype: validation only, no real authentication or session.
        // Redirect to the default End-user role preview when a seeded consumer exists.
        var usersResult = await apiClient.GetUsersAsync(cancellationToken);
        var defaultConsumer = (usersResult.Value ?? [])
            .Where(user => string.Equals(user.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(user => string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
            .ThenBy(user => user.UserId)
            .FirstOrDefault();

        if (defaultConsumer is not null)
        {
            return RedirectToAction("RolePreview", "Home", new
            {
                userId = defaultConsumer.UserId,
                page = "dashboard",
            });
        }

        return RedirectToAction("Index", "Home");
    }

    [HttpGet("/forgot-password")]
    public IActionResult ForgotPassword()
        => View(new ForgotPasswordViewModel());

    [HttpPost("/forgot-password")]
    [ValidateAntiForgeryToken]
    public IActionResult ForgotPassword(ForgotPasswordViewModel model)
    {
        model.Email = model.Email?.Trim() ?? string.Empty;
        ModelState.Clear();

        if (!TryValidateModel(model))
        {
            return View(model);
        }

        // Phase 1 UI prototype: no email is sent; route to informational preview.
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
            Token = string.IsNullOrWhiteSpace(token) ? "sample-token" : token,
        });

    [HttpPost("/reset-password/{token?}")]
    [ValidateAntiForgeryToken]
    public IActionResult ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            model.NewPassword = string.Empty;
            model.ConfirmPassword = string.Empty;
            return View(model);
        }

        // Phase 1 UI prototype: validation only; no token verification or password persistence.
        return RedirectToAction(nameof(PasswordUpdated));
    }

    [HttpGet("/password-updated")]
    public IActionResult PasswordUpdated()
        => View();

    private async Task<IReadOnlyList<LoginRoleLinkViewModel>> BuildRoleLinksAsync(
        CancellationToken cancellationToken)
    {
        var usersResult = await apiClient.GetUsersAsync(cancellationToken);
        var users = usersResult.Value ?? [];

        string ResolveRoleUrl(string role)
        {
            var match = users
                .Where(user => string.Equals(user.Role, role, StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(user => string.Equals(user.Status, "Active", StringComparison.OrdinalIgnoreCase))
                .ThenBy(user => user.UserId)
                .FirstOrDefault();

            return match is not null
                ? Url.Action("RolePreview", "Home", new { userId = match.UserId, page = "dashboard" }) ?? "/Home/Index"
                : Url.Action("Index", "Home") ?? "/Home/Index";
        }

        return
        [
            new("End-user", "Bills & usage", "user", ResolveRoleUrl("Consumer")),
            new("Zone Admin", "Zone & meters", "map-pin", ResolveRoleUrl("ZoneAdmin")),
            new("Enterprise", "All zones", "building", ResolveRoleUrl("EnterpriseAdmin")),
        ];
    }
}
