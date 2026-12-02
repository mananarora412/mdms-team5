using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EnterpriseController(IMdmsApiClient apiClient) : Controller
{
    [HttpGet]
    public IActionResult Index(int userId)
        => RedirectToAction(nameof(Dashboard), new { userId });

    [HttpGet]
    public Task<IActionResult> Dashboard(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "dashboard",
            "Enterprise Dashboard",
            "Organization-wide summary cards, zone consumption averages, and recent critical alerts.",
            "GET /api/dashboards/enterprise",
            cancellationToken: cancellationToken);

    [HttpGet]
    public Task<IActionResult> Zones(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "zones",
            "Zone Management",
            "Zone directory, assigned admins, meter counts, and preview zone actions.",
            "GET /api/zones, GET /api/users, GET /api/meters",
            cancellationToken: cancellationToken);

    [HttpGet("Enterprise/ZoneDetails/{id:int?}")]
    [HttpGet("Enterprise/Zones/{id:int}")]
    public Task<IActionResult> ZoneDetails(int id, int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "zones",
            id > 0 ? $"Zone Details (#{id})" : "Zone Details",
            "Contextual zone summary, meters tab, and users tab (keeps Zone Management active in sidebar).",
            "GET /api/zones/{id}, GET /api/meters/zone/{id}, GET /api/users/zone/{id}",
            zoneId: id > 0 ? id : null,
            cancellationToken: cancellationToken);

    [HttpGet]
    public Task<IActionResult> Meters(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "meters",
            "Meter Management",
            "Enterprise meter inventory with zone filter and consumption-by-zone chart.",
            "GET /api/meters, GET /api/zones, GET /api/dashboards/enterprise",
            cancellationToken: cancellationToken);

    [HttpGet]
    public Task<IActionResult> Users(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "users",
            "User & Role Management",
            "Admins and Consumers tabs with yearly active/deactivated status doughnut chart.",
            "GET /api/users, GET /api/analytics/user-status",
            cancellationToken: cancellationToken);

    [HttpGet]
    public Task<IActionResult> Reports(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "reports",
            "Reports & Analytics",
            "Grouped zone consumption comparisons and period filters.",
            "GET /api/reports/zone-comparison, GET /api/analytics/consumption",
            cancellationToken: cancellationToken);

    [HttpGet]
    public Task<IActionResult> Alerts(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "alerts",
            "Alerts",
            "Enterprise-wide alerts table with zone, severity, and status filters.",
            "GET /api/alerts, GET /api/zones",
            cancellationToken: cancellationToken);

    [HttpGet]
    public Task<IActionResult> AuditLogs(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "audit-logs",
            "Audit Logs",
            "Read-only organization audit trail with user, status, and date filters.",
            "GET /api/auditlogs, GET /api/users",
            cancellationToken: cancellationToken);

    [HttpGet]
    public Task<IActionResult> Settings(int userId, CancellationToken cancellationToken)
        => RenderPlaceholderAsync(
            userId,
            "settings",
            "Settings & Configuration",
            "Enterprise retention, security policy, localization, and notification defaults (read-only preview).",
            "GET /api/enterprisesettings",
            cancellationToken: cancellationToken);

    private async Task<IActionResult> RenderPlaceholderAsync(
        int userId,
        string activeKey,
        string pageTitle,
        string routeDescription,
        string apiDependencies,
        int? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = userId > 0
            ? await apiClient.GetUserAsync(userId, cancellationToken)
            : ApiReadResult<UserApiResponse>.Failure("Choose a valid demo identity.");

        var navigation = RoleNavigationCatalog.Create(identityResult.Value, activeKey);
        ViewData["DemoUserId"] = identityResult.Value?.UserId;
        ViewData["RoleNavigation"] = navigation;

        return View(
            "Placeholder",
            new EnterprisePlaceholderViewModel(
                identityResult.Value,
                identityResult.ErrorMessage,
                pageTitle,
                activeKey,
                routeDescription,
                apiDependencies,
                zoneId));
    }
}
