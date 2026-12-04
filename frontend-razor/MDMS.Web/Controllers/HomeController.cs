using System.Diagnostics;
using MDMS.Web.Services.Auth;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class HomeController(ICurrentUserAccessor currentUserAccessor) : Controller
{
    [AllowAnonymous]
    [HttpGet("/")]
    [HttpGet("/Home/Index")]
    public IActionResult Index()
    {
        if (!currentUserAccessor.IsAuthenticated)
        {
            return RedirectToAction("Login", "Account");
        }

        return currentUserAccessor.Role switch
        {
            MdmsRoles.EnterpriseAdmin => RedirectToAction("Dashboard", "Enterprise"),
            MdmsRoles.ZoneAdmin => RedirectToAction("Dashboard", "Zone"),
            MdmsRoles.Consumer => RedirectToAction("Dashboard", "EndUser"),
            _ => RedirectToAction("Login", "Account"),
        };
    }

    [AllowAnonymous]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        Response.StatusCode = StatusCodes.Status500InternalServerError;
        return View(new ErrorViewModel
        {
            RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier,
        });
    }
}
