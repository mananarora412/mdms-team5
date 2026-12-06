using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace MDMS.Web.Controllers;

[AllowAnonymous]
public sealed class UtilityController(IStringLocalizer<SharedResource> localizer) : Controller
{
    [HttpGet("/access-denied")]
    public IActionResult AccessDenied()
    {
        ViewData["Title"] = localizer["Utility_AccessDeniedTitle"].Value;
        return View("UtilityPage", BuildAccessDeniedModel());
    }

    [HttpGet("/session-expired")]
    public IActionResult SessionExpired()
    {
        ViewData["Title"] = localizer["Utility_SessionExpiredTitle"].Value;
        return View("UtilityPage", new UtilityPageViewModel(
            Eyebrow: localizer["Utility_SessionExpiredEyebrow"].Value,
            Title: localizer["Utility_SessionExpiredTitle"].Value,
            Description: localizer["Utility_SessionExpiredDesc"].Value,
            Icon: "clock",
            IconTone: "warning",
            EyebrowTone: "warning",
            PrimaryActionLabel: localizer["Common_BackToLogin"].Value));
    }

    [HttpGet("/maintenance")]
    public IActionResult Maintenance()
    {
        ViewData["Title"] = localizer["Utility_MaintenanceTitle"].Value;
        return View("UtilityPage", new UtilityPageViewModel(
            Eyebrow: localizer["Utility_MaintenanceEyebrow"].Value,
            Title: localizer["Utility_MaintenanceTitle"].Value,
            Description: localizer["Utility_MaintenanceDesc"].Value,
            Icon: "wrench",
            IconTone: "warning",
            EyebrowTone: "warning",
            ShowReloadButton: true,
            PrimaryActionLabel: localizer["Common_BackToLogin"].Value));
    }

    [HttpGet("/not-found")]
    public IActionResult NotFoundPage()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        ViewData["Title"] = localizer["Utility_NotFoundTitle"].Value;
        return View("UtilityPage", BuildNotFoundModel());
    }

    [HttpGet("/error")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult ServerError()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        ViewData["Title"] = "Server error";
        return View("UtilityPage", new UtilityPageViewModel(
            Eyebrow: "Error 500",
            Title: "Something went wrong",
            Description: "An unexpected error occurred while loading this page. Please try reloading or return to login.",
            Icon: "alert-triangle",
            IconTone: "destructive",
            EyebrowTone: "destructive",
            ShowReloadButton: true));
    }

    [Route("/status/{statusCode:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int statusCode)
    {
        Response.StatusCode = statusCode;

        if (statusCode == StatusCodes.Status404NotFound)
        {
            ViewData["Title"] = "Page not found";
            return View("UtilityPage", BuildNotFoundModel());
        }

        if (statusCode == StatusCodes.Status403Forbidden)
        {
            ViewData["Title"] = "Access denied";
            return View("UtilityPage", BuildAccessDeniedModel());
        }

        ViewData["Title"] = $"Status {statusCode}";
        return View("UtilityPage", new UtilityPageViewModel(
            Eyebrow: $"Status {statusCode}",
            Title: "Request could not be completed",
            Description: "The requested page could not be displayed. Please go back or return to login.",
            Icon: "alert-circle",
            IconTone: "neutral",
            ShowBackButton: true));
    }

    private UtilityPageViewModel BuildNotFoundModel() => new(
        Eyebrow: localizer["Utility_NotFoundEyebrow"].Value,
        Title: localizer["Utility_NotFoundTitle"].Value,
        Description: localizer["Utility_NotFoundDesc"].Value,
        Icon: "alert-circle",
        IconTone: "neutral",
        ShowBackButton: true,
        PrimaryActionLabel: localizer["Common_BackToLogin"].Value);

    private UtilityPageViewModel BuildAccessDeniedModel() => new(
        Eyebrow: localizer["Utility_AccessDeniedEyebrow"].Value,
        Title: localizer["Utility_AccessDeniedTitle"].Value,
        Description: localizer["Utility_AccessDeniedDesc"].Value,
        Icon: "shield-alert",
        IconTone: "destructive",
        EyebrowTone: "destructive",
        ShowBackButton: true,
        PrimaryActionLabel: localizer["Common_BackToLogin"].Value);
}
