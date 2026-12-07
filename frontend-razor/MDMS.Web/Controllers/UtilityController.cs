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
        ViewData["Title"] = localizer["Utility_ServerErrorTitle"].Value;
        return View("UtilityPage", new UtilityPageViewModel(
            Eyebrow: localizer["Utility_Error500Eyebrow"].Value,
            Title: localizer["Common_ErrorTitle"].Value,
            Description: localizer["Utility_ServerErrorDesc"].Value,
            Icon: "alert-triangle",
            IconTone: "destructive",
            EyebrowTone: "destructive",
            ShowReloadButton: true,
            PrimaryActionLabel: localizer["Common_BackToLogin"].Value));
    }

    [Route("/status/{statusCode:int}")]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Status(int statusCode)
    {
        Response.StatusCode = statusCode;

        if (statusCode == StatusCodes.Status404NotFound)
        {
            ViewData["Title"] = localizer["Utility_NotFoundTitle"].Value;
            return View("UtilityPage", BuildNotFoundModel());
        }

        if (statusCode == StatusCodes.Status403Forbidden)
        {
            ViewData["Title"] = localizer["Utility_AccessDeniedTitle"].Value;
            return View("UtilityPage", BuildAccessDeniedModel());
        }

        ViewData["Title"] = localizer["Utility_StatusEyebrow", statusCode].Value;
        return View("UtilityPage", new UtilityPageViewModel(
            Eyebrow: localizer["Utility_StatusEyebrow", statusCode].Value,
            Title: localizer["Utility_StatusTitle"].Value,
            Description: localizer["Utility_StatusDesc"].Value,
            Icon: "alert-circle",
            IconTone: "neutral",
            ShowBackButton: true,
            PrimaryActionLabel: localizer["Common_BackToLogin"].Value));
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
