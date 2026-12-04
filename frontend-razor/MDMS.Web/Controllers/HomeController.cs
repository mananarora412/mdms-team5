using System.Diagnostics;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class HomeController(IMdmsApiClient apiClient) : Controller
{
    public async Task<IActionResult> Index(CancellationToken cancellationToken)
    {
        var zonesTask = apiClient.GetZonesAsync(cancellationToken);
        var usersTask = apiClient.GetUsersAsync(cancellationToken);
        await Task.WhenAll(zonesTask, usersTask);

        var zones = await zonesTask;
        var users = await usersTask;
        var zoneNames = (zones.Value ?? [])
            .ToDictionary(zone => zone.ZoneId, zone => zone.ZoneName);

        var identities = (users.Value ?? [])
            .OrderBy(user => user.Role)
            .ThenBy(user => user.FullName, StringComparer.OrdinalIgnoreCase)
            .Select(user => new DemoIdentityOptionViewModel(
                user.UserId,
                user.FullName,
                user.Email,
                user.Role,
                user.ZoneId,
                user.ZoneId is int zoneId && zoneNames.TryGetValue(zoneId, out var zoneName)
                    ? zoneName
                    : null))
            .ToArray();

        return View(new HomeIndexViewModel
        {
            Zones = zones.Value ?? [],
            DemoIdentities = identities,
            ZoneError = zones.ErrorMessage,
            IdentityError = users.ErrorMessage,
        });
    }

    [HttpGet]
    public async Task<IActionResult> RolePreview(int userId, string? page, CancellationToken cancellationToken)
    {
        var result = userId > 0
            ? await apiClient.GetUserAsync(userId, cancellationToken)
            : ApiReadResult<UserApiResponse>.Failure("Choose a valid demo identity.");

        if (result.IsSuccess && result.Value is { } identity)
        {
            if (string.Equals(identity.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
            {
                if (string.IsNullOrWhiteSpace(page) || string.Equals(page, "dashboard", StringComparison.OrdinalIgnoreCase))
                {
                    return RedirectToAction("Dashboard", "EndUserDashboard", new { userId = identity.UserId });
                }

                if (string.Equals(page, "bills", StringComparison.OrdinalIgnoreCase))
                {
                    return RedirectToAction("Bills", "EndUserBills", new { userId = identity.UserId });
                }

                if (string.Equals(page, "meter-data", StringComparison.OrdinalIgnoreCase))
                {
                    return RedirectToAction("MeterData", "EndUserMeterData", new { userId = identity.UserId });
                }

                if (string.Equals(page, "alerts", StringComparison.OrdinalIgnoreCase))
                {
                    return RedirectToAction("Alerts", "EndUserAlerts", new { userId = identity.UserId });
                }
            }

            if (string.Equals(identity.Role, "ZoneAdmin", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Dashboard", "Zone", new { userId = identity.UserId });
            }

            if (string.Equals(identity.Role, "EnterpriseAdmin", StringComparison.OrdinalIgnoreCase))
            {
                return RedirectToAction("Dashboard", "Enterprise", new { userId = identity.UserId });
            }
        }

        var navigation = RoleNavigationCatalog.Create(result.Value, page ?? "dashboard");
        ViewData["DemoUserId"] = result.Value?.UserId;
        ViewData["RoleNavigation"] = navigation;
        return View(new RolePreviewViewModel(result.Value, result.ErrorMessage, navigation));
    }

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
