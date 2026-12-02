using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EnterpriseController(IMdmsApiClient apiClient) : Controller
{
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet]
    public IActionResult Index(int userId)
        => RedirectToAction(nameof(Dashboard), new { userId });

    [HttpGet]
    public async Task<IActionResult> Dashboard(int userId, CancellationToken cancellationToken)
    {
        var identityResult = await LoadIdentityAsync(userId, "dashboard", cancellationToken);
        var header = new PageHeaderViewModel(
            "Enterprise Dashboard",
            "Monitor distribution zones, smart meters, average consumption, and critical alerts.",
            "Enterprise Overview");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new EnterpriseDashboardViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var dashboardResult = await apiClient.GetEnterpriseDashboardAsync(cancellationToken);
        if (!dashboardResult.IsSuccess || dashboardResult.Value is null)
        {
            return View(new EnterpriseDashboardViewModel
            {
                Identity = identityResult.Value,
                DashboardError = dashboardResult.ErrorMessage ?? "The backend returned no dashboard data.",
                Header = header,
            });
        }

        var dashboard = dashboardResult.Value;
        var zonesUrl = Url.Action(nameof(Zones), new { userId = identityResult.Value.UserId });
        var metersUrl = Url.Action(nameof(Meters), new { userId = identityResult.Value.UserId });
        var alertsUrl = Url.Action(nameof(Alerts), new { userId = identityResult.Value.UserId });

        var kpiCards = new List<StatCardViewModel>
        {
            new(
                "Total Zones",
                dashboard.TotalZones.ToString("N0", CultureInfo.InvariantCulture),
                $"{dashboard.ActiveZones} active · {dashboard.DeactivatedZones} deactivated",
                zonesUrl),
            new(
                "Total Meters",
                dashboard.TotalMeters.ToString("N0", CultureInfo.InvariantCulture),
                $"{dashboard.ActiveMeters} active · {dashboard.PendingMeters} pending · {dashboard.DeactivatedMeters} deactivated",
                metersUrl),
            new(
                "Critical Alerts",
                dashboard.TotalCriticalAlerts.ToString("N0", CultureInfo.InvariantCulture),
                $"{dashboard.PendingCriticalAlerts} pending ({dashboard.OpenCriticalAlerts} open · {dashboard.AcknowledgedCriticalAlerts} acknowledged)",
                alertsUrl),
        };

        var zoneAverages = dashboard.ZoneConsumptionAverages ?? [];
        var hasChartData = dashboard.HasConsumptionData && zoneAverages.Any(z => z.HasData);
        var consumptionSubtitle = string.IsNullOrWhiteSpace(dashboard.CurrentPeriodLabel)
            ? $"Network average: {dashboard.NetworkAveragePerMeterKwh.ToString("N2", CultureInfo.InvariantCulture)} {dashboard.Unit}/meter"
            : $"{dashboard.CurrentPeriodLabel} · Network avg: {dashboard.NetworkAveragePerMeterKwh.ToString("N2", CultureInfo.InvariantCulture)} {dashboard.Unit}/meter";

        ChartCardViewModel? consumptionChart = null;
        if (hasChartData)
        {
            var labels = zoneAverages.Select(z => z.ZoneName).ToArray();
            var values = zoneAverages.Select(z => z.HasData ? z.AverageConsumptionPerMeterKwh : 0m).ToArray();
            consumptionChart = new ChartCardViewModel(
                CanvasId: "enterprise-zone-consumption-chart",
                Title: "Average Consumption per Zone",
                Subtitle: consumptionSubtitle,
                AccessibleDescription: $"Bar chart of average electricity consumption per meter across {zoneAverages.Count} zones in {dashboard.Unit}.",
                Chart: new ChartConfigViewModel(
                    Type: "bar",
                    Labels: labels,
                    Datasets:
                    [
                        new ChartDatasetViewModel(
                            Label: $"Avg consumption ({dashboard.Unit}/meter)",
                            Data: values,
                            ColorIndex: 0)
                    ],
                    Unit: dashboard.Unit,
                    ShowLegend: false));
        }

        var recentAlerts = dashboard.RecentCriticalAlerts ?? [];
        var alertsTable = new DataTableViewModel
        {
            Caption = "Recent critical alerts across distribution zones",
            Columns =
            [
                new("title", "Alert"),
                new("zone", "Zone"),
                new("meter", "Meter"),
                new("severity", "Severity"),
                new("status", "Status"),
                new("createdAt", "Created"),
            ],
            Rows = recentAlerts.Select(alert => new DataTableRowViewModel(
                alert.AlertId.ToString(CultureInfo.InvariantCulture),
                new Dictionary<string, DataTableCellViewModel>
                {
                    ["title"] = new(alert.Title),
                    ["zone"] = new(alert.ZoneName),
                    ["meter"] = new(string.IsNullOrWhiteSpace(alert.MeterNumber) ? "—" : alert.MeterNumber),
                    ["severity"] = new(alert.Severity, alert.Severity),
                    ["status"] = new(alert.Status, alert.Status),
                    ["createdAt"] = new(FormatIstTimestamp(alert.CreatedAt)),
                })).ToArray(),
            EmptyTitle = "No critical alerts",
            EmptyDescription = "There are no recent critical alerts across the network.",
        };

        return View(new EnterpriseDashboardViewModel
        {
            Identity = identityResult.Value,
            Header = header,
            KpiCards = kpiCards,
            ConsumptionChart = consumptionChart,
            HasConsumptionData = hasChartData,
            ConsumptionSubtitle = consumptionSubtitle,
            RecentAlertsTable = alertsTable,
            ViewAllAlertsUrl = alertsUrl,
        });
    }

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
        var identityResult = await LoadIdentityAsync(userId, activeKey, cancellationToken);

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

    private async Task<ApiReadResult<UserApiResponse>> LoadIdentityAsync(
        int userId,
        string activeKey,
        CancellationToken cancellationToken)
    {
        var identityResult = userId > 0
            ? await apiClient.GetUserAsync(userId, cancellationToken)
            : ApiReadResult<UserApiResponse>.Failure("Choose a valid demo identity.");

        var navigation = RoleNavigationCatalog.Create(identityResult.Value, activeKey);
        ViewData["DemoUserId"] = identityResult.Value?.UserId;
        ViewData["RoleNavigation"] = navigation;

        return identityResult;
    }

    private static string FormatIstTimestamp(DateTime? utcTimestamp)
    {
        if (utcTimestamp is null)
        {
            return "—";
        }

        var utc = utcTimestamp.Value.Kind == DateTimeKind.Utc
            ? utcTimestamp.Value
            : DateTime.SpecifyKind(utcTimestamp.Value, DateTimeKind.Utc);

        var ist = TimeZoneInfo.ConvertTimeFromUtc(utc, IstTimeZone);
        return $"{ist.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture)} IST";
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "IST");
        }
    }
}
