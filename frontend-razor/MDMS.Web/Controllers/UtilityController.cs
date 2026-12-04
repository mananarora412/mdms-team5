using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[AllowAnonymous]
public sealed class UtilityController : Controller
{
    [HttpGet("/access-denied")]
    public IActionResult AccessDenied()
    {
        ViewData["Title"] = "Access denied";
        return View("UtilityPage", BuildAccessDeniedModel());
    }

    [HttpGet("/maintenance")]
    public IActionResult Maintenance()
    {
        ViewData["Title"] = "Scheduled maintenance";
        return View("UtilityPage", new UtilityPageViewModel(
            Eyebrow: "System Notice",
            Title: "Scheduled maintenance",
            Description: "MDMS is currently undergoing routine maintenance and will be back online shortly. Thank you for your patience.",
            Icon: "wrench",
            IconTone: "warning",
            EyebrowTone: "warning",
            ShowReloadButton: true));
    }

    [HttpGet("/not-found")]
    public IActionResult NotFoundPage()
    {
        Response.StatusCode = StatusCodes.Status404NotFound;
        ViewData["Title"] = "Page not found";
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

    private static UtilityPageViewModel BuildNotFoundModel() => new(
        Eyebrow: "Error 404",
        Title: "Page not found",
        Description: "The page you are looking for doesn't exist or may have been moved.",
        Icon: "alert-circle",
        IconTone: "neutral",
        ShowBackButton: true);

    private static UtilityPageViewModel BuildAccessDeniedModel() => new(
        Eyebrow: "Error 403",
        Title: "Access denied",
        Description: "You do not have permission to view this page. Contact your administrator if you need access.",
        Icon: "shield-alert",
        IconTone: "destructive",
        EyebrowTone: "destructive",
        ShowBackButton: true);
}
