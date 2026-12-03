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
    public Task<IActionResult> Zones(
        int userId,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
        => BuildZonesViewAsync(
            userId,
            search,
            status,
            sortBy,
            sortDir,
            page,
            pageSize,
            formInput: null,
            formErrors: null,
            openFormModal: false,
            previewNotice: null,
            cancellationToken);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateZonePreview(
        int userId,
        [Bind(Prefix = "FormInput")] ZonePreviewFormInput formInput,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid)
        {
            var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in ModelState)
            {
                var message = entry.Value.Errors.FirstOrDefault()?.ErrorMessage;
                if (!string.IsNullOrWhiteSpace(message))
                {
                    var key = entry.Key.StartsWith("FormInput.", StringComparison.OrdinalIgnoreCase)
                        ? entry.Key["FormInput.".Length..]
                        : entry.Key;
                    errors[key] = message;
                }
            }

            return await BuildZonesViewAsync(
                userId,
                search,
                status,
                sortBy,
                sortDir,
                page,
                pageSize,
                formInput,
                errors,
                openFormModal: true,
                previewNotice: null,
                cancellationToken);
        }

        var actionLabel = formInput.ZoneId.HasValue ? "Edit Zone" : "Add Zone";
        var notice = $"{actionLabel} validation passed for \"{formInput.ZoneName.Trim()}\". Phase 1 preview only — no zone was created or modified.";

        return await BuildZonesViewAsync(
            userId,
            search,
            status,
            sortBy,
            sortDir,
            page,
            pageSize,
            formInput: new ZonePreviewFormInput(),
            formErrors: null,
            openFormModal: false,
            previewNotice: notice,
            cancellationToken);
    }

    [HttpGet("Enterprise/ZoneDetails/{id:int?}")]
    [HttpGet("Enterprise/Zones/{id:int}")]
    public async Task<IActionResult> ZoneDetails(
        int id,
        int userId,
        string? tab = "meters",
        string? search = null,
        string? status = null,
        string? role = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "zones", cancellationToken);
        var backUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.Action(nameof(Zones), new { userId }) ?? "/Enterprise/Zones";

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new EnterpriseZoneDetailsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                BackToZonesUrl = backUrl,
                Header = new PageHeaderViewModel("Zone Details", "Unable to load demo identity.", "Enterprise Administration"),
            });
        }

        var safeUserId = identityResult.Value.UserId;
        if (id <= 0)
        {
            return View(new EnterpriseZoneDetailsViewModel
            {
                Identity = identityResult.Value,
                IsNotFound = true,
                ZoneError = "A valid positive zone ID is required.",
                BackToZonesUrl = backUrl,
                Header = new PageHeaderViewModel("Zone Not Found", "The requested zone ID is invalid.", "Enterprise Administration", "Back to Zone Management", backUrl),
            });
        }

        var zoneResult = await apiClient.GetZoneDetailsAsync(id, cancellationToken);
        if (!zoneResult.IsSuccess || zoneResult.Value is null)
        {
            var isNotFound = zoneResult.ErrorMessage?.Contains("not found", StringComparison.OrdinalIgnoreCase) == true;
            return View(new EnterpriseZoneDetailsViewModel
            {
                Identity = identityResult.Value,
                IsNotFound = isNotFound,
                ZoneError = zoneResult.ErrorMessage ?? "The requested zone could not be loaded.",
                BackToZonesUrl = backUrl,
                Header = new PageHeaderViewModel(
                    isNotFound ? "Zone Not Found" : "Zone Details",
                    isNotFound ? "The requested distribution zone does not exist." : "Unable to load zone details.",
                    "Enterprise Administration",
                    "Back to Zone Management",
                    backUrl),
            });
        }

        var zone = zoneResult.Value;
        var activeTab = string.Equals(tab, "users", StringComparison.OrdinalIgnoreCase) ? "users" : "meters";
        var normalizedPage = NormalizePage(page);
        var normalizedPageSize = NormalizePageSize(pageSize);
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        var normalizedRole = string.IsNullOrWhiteSpace(role) ? null : role.Trim();

        var subtitleParts = new List<string>();
        if (!string.IsNullOrWhiteSpace(zone.Location)) subtitleParts.Add(zone.Location);
        if (!string.IsNullOrWhiteSpace(zone.Pincode)) subtitleParts.Add($"Pincode {zone.Pincode}");

        var header = new PageHeaderViewModel(
            zone.ZoneName,
            subtitleParts.Count > 0 ? string.Join(" · ", subtitleParts) : "Distribution zone overview and scoped resources.",
            $"Zone Details · #{zone.ZoneId}",
            "Back to Zone Management",
            backUrl);

        var summaryCards = new List<StatCardViewModel>
        {
            new(
                "Zone Status",
                zone.Status,
                $"Admin: {zone.AdminName ?? "Unassigned"}"),
            new(
                "Total Meters",
                zone.MeterCount.ToString("N0", CultureInfo.InvariantCulture),
                $"{zone.ActiveMeterCount} active · {zone.PendingMeterCount} pending · {zone.DeactivatedMeterCount} deactivated"),
            new(
                "Customers",
                zone.CustomerCount.ToString("N0", CultureInfo.InvariantCulture),
                "Registered consumers in zone"),
        };

        var tabs = new TabsViewModel(
            "Zone details sections",
            [
                new("meters", $"Meters ({zone.MeterCount})", Url.Action(nameof(ZoneDetails), new { id = zone.ZoneId, userId = safeUserId, tab = "meters", returnUrl }) ?? "#", activeTab == "meters"),
                new("users", "Users", Url.Action(nameof(ZoneDetails), new { id = zone.ZoneId, userId = safeUserId, tab = "users", returnUrl }) ?? "#", activeTab == "users"),
            ]);

        string? tabError = null;
        var totalCount = 0;
        DataTableViewModel activeTable;

        if (activeTab == "users")
        {
            var usersResult = await apiClient.GetUsersPagedAsync(
                new UserPagedApiQuery
                {
                    ZoneId = zone.ZoneId,
                    Search = normalizedSearch,
                    Role = normalizedRole,
                    Status = normalizedStatus,
                    SortBy = sortBy,
                    SortDir = sortDir,
                    Page = normalizedPage,
                    PageSize = normalizedPageSize,
                },
                cancellationToken);

            if (!usersResult.IsSuccess || usersResult.Value is null)
            {
                tabError = usersResult.ErrorMessage ?? "Unable to load users for this zone.";
                activeTable = new DataTableViewModel { Caption = "Zone users" };
            }
            else
            {
                var paged = usersResult.Value;
                totalCount = paged.TotalCount;

                string UserSortUrl(string col) => Url.Action(nameof(ZoneDetails), new
                {
                    id = zone.ZoneId,
                    userId = safeUserId,
                    tab = "users",
                    search = normalizedSearch,
                    role = normalizedRole,
                    status = normalizedStatus,
                    sortBy = col,
                    sortDir = NextSortDir(sortBy, sortDir, col),
                    page = 1,
                    pageSize = normalizedPageSize,
                    returnUrl,
                }) ?? "#";

                string UserPageUrl(int targetPage) => Url.Action(nameof(ZoneDetails), new
                {
                    id = zone.ZoneId,
                    userId = safeUserId,
                    tab = "users",
                    search = normalizedSearch,
                    role = normalizedRole,
                    status = normalizedStatus,
                    sortBy,
                    sortDir,
                    page = targetPage,
                    pageSize = normalizedPageSize,
                    returnUrl,
                }) ?? "#";

                activeTable = new DataTableViewModel
                {
                    Caption = $"Users in {zone.ZoneName}",
                    Columns =
                    [
                        new("userId", "ID", Sortable: true, SortUrl: UserSortUrl("userId"), SortDirection: ActiveSortDir(sortBy, sortDir, "userId")),
                        new("fullName", "Name", Sortable: true, SortUrl: UserSortUrl("fullName"), SortDirection: ActiveSortDir(sortBy, sortDir, "fullName")),
                        new("email", "Email", Sortable: true, SortUrl: UserSortUrl("email"), SortDirection: ActiveSortDir(sortBy, sortDir, "email")),
                        new("role", "Role", Sortable: true, SortUrl: UserSortUrl("role"), SortDirection: ActiveSortDir(sortBy, sortDir, "role")),
                        new("meterCount", "Meters", Sortable: true, SortUrl: UserSortUrl("meterCount"), SortDirection: ActiveSortDir(sortBy, sortDir, "meterCount")),
                        new("status", "Status", Sortable: true, SortUrl: UserSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
                    ],
                    Rows = paged.Items.Select(u => new DataTableRowViewModel(
                        u.UserId.ToString(CultureInfo.InvariantCulture),
                        new Dictionary<string, DataTableCellViewModel>
                        {
                            ["userId"] = new(u.UserId.ToString(CultureInfo.InvariantCulture)),
                            ["fullName"] = new(u.FullName),
                            ["email"] = new(u.Email),
                            ["role"] = new(u.Role),
                            ["meterCount"] = new(u.MeterCount.ToString("N0", CultureInfo.InvariantCulture)),
                            ["status"] = new(u.Status, u.Status),
                        })).ToArray(),
                    EmptyTitle = "No users match the current filters",
                    EmptyDescription = $"No users were found in {zone.ZoneName} for the selected criteria.",
                    Pagination = BuildPagination(paged, UserPageUrl),
                };
            }
        }
        else
        {
            var metersResult = await apiClient.GetMetersPagedAsync(
                new MeterPagedApiQuery
                {
                    ZoneId = zone.ZoneId,
                    Search = normalizedSearch,
                    Status = normalizedStatus,
                    SortBy = sortBy,
                    SortDir = sortDir,
                    Page = normalizedPage,
                    PageSize = normalizedPageSize,
                },
                cancellationToken);

            if (!metersResult.IsSuccess || metersResult.Value is null)
            {
                tabError = metersResult.ErrorMessage ?? "Unable to load meters for this zone.";
                activeTable = new DataTableViewModel { Caption = "Zone meters" };
            }
            else
            {
                var paged = metersResult.Value;
                totalCount = paged.TotalCount;

                string MeterSortUrl(string col) => Url.Action(nameof(ZoneDetails), new
                {
                    id = zone.ZoneId,
                    userId = safeUserId,
                    tab = "meters",
                    search = normalizedSearch,
                    status = normalizedStatus,
                    sortBy = col,
                    sortDir = NextSortDir(sortBy, sortDir, col),
                    page = 1,
                    pageSize = normalizedPageSize,
                    returnUrl,
                }) ?? "#";

                string MeterPageUrl(int targetPage) => Url.Action(nameof(ZoneDetails), new
                {
                    id = zone.ZoneId,
                    userId = safeUserId,
                    tab = "meters",
                    search = normalizedSearch,
                    status = normalizedStatus,
                    sortBy,
                    sortDir,
                    page = targetPage,
                    pageSize = normalizedPageSize,
                    returnUrl,
                }) ?? "#";

                activeTable = new DataTableViewModel
                {
                    Caption = $"Meters in {zone.ZoneName}",
                    Columns =
                    [
                        new("meterNumber", "Meter Number", Sortable: true, SortUrl: MeterSortUrl("meterNumber"), SortDirection: ActiveSortDir(sortBy, sortDir, "meterNumber")),
                        new("ownerName", "Owner", Sortable: true, SortUrl: MeterSortUrl("ownerName"), SortDirection: ActiveSortDir(sortBy, sortDir, "ownerName")),
                        new("tariffCategory", "Tariff", Sortable: true, SortUrl: MeterSortUrl("tariffCategory"), SortDirection: ActiveSortDir(sortBy, sortDir, "tariffCategory")),
                        new("lastReading", "Last Reading", Sortable: true, SortUrl: MeterSortUrl("lastReading"), SortDirection: ActiveSortDir(sortBy, sortDir, "lastReading")),
                        new("status", "Status", Sortable: true, SortUrl: MeterSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
                    ],
                    Rows = paged.Items.Select(m => new DataTableRowViewModel(
                        m.MeterId.ToString(CultureInfo.InvariantCulture),
                        new Dictionary<string, DataTableCellViewModel>
                        {
                            ["meterNumber"] = new(m.MeterNumber),
                            ["ownerName"] = new(m.OwnerName),
                            ["tariffCategory"] = new(string.IsNullOrWhiteSpace(m.TariffCategory) ? "—" : m.TariffCategory),
                            ["lastReading"] = new(m.LastReading.HasValue ? $"{m.LastReading.Value.ToString("N2", CultureInfo.InvariantCulture)} kWh" : "—"),
                            ["status"] = new(m.Status, m.Status),
                        })).ToArray(),
                    EmptyTitle = "No meters match the current filters",
                    EmptyDescription = $"No meters were found in {zone.ZoneName} for the selected criteria.",
                    Pagination = BuildPagination(paged, MeterPageUrl),
                };
            }
        }

        var statusOptions = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(normalizedStatus)),
            new("Active", "Active", string.Equals(normalizedStatus, "Active", StringComparison.OrdinalIgnoreCase)),
            new("Pending", "Pending", string.Equals(normalizedStatus, "Pending", StringComparison.OrdinalIgnoreCase)),
            new("Deactivated", "Deactivated", string.Equals(normalizedStatus, "Deactivated", StringComparison.OrdinalIgnoreCase)),
        };

        var roleOptions = new List<SelectOptionViewModel>
        {
            new("", "All roles", string.IsNullOrWhiteSpace(normalizedRole)),
            new("ZoneAdmin", "ZoneAdmin", string.Equals(normalizedRole, "ZoneAdmin", StringComparison.OrdinalIgnoreCase)),
            new("Consumer", "Consumer", string.Equals(normalizedRole, "Consumer", StringComparison.OrdinalIgnoreCase)),
        };

        return View(new EnterpriseZoneDetailsViewModel
        {
            Identity = identityResult.Value,
            Zone = zone,
            Header = header,
            SummaryCards = summaryCards,
            BackToZonesUrl = backUrl,
            ReturnUrl = returnUrl,
            ActiveTab = activeTab,
            Tabs = tabs,
            TabError = tabError,
            Search = normalizedSearch,
            Status = normalizedStatus,
            Role = normalizedRole,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount,
            ResetUrl = Url.Action(nameof(ZoneDetails), new { id = zone.ZoneId, userId = safeUserId, tab = activeTab, returnUrl }) ?? "#",
            StatusOptions = statusOptions,
            RoleOptions = roleOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            ActiveTable = activeTable,
        });
    }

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

    private async Task<IActionResult> BuildZonesViewAsync(
        int userId,
        string? search,
        string? status,
        string? sortBy,
        string? sortDir,
        int page,
        int pageSize,
        ZonePreviewFormInput? formInput,
        IReadOnlyDictionary<string, string>? formErrors,
        bool openFormModal,
        string? previewNotice,
        CancellationToken cancellationToken)
    {
        var identityResult = await LoadIdentityAsync(userId, "zones", cancellationToken);
        var header = new PageHeaderViewModel(
            "Zone Management",
            "Manage distribution zones, assigned zone admins, and meter coverage.",
            "Enterprise Administration",
            ActionLabel: "Add Zone",
            ActionDialogTarget: "zone-form-modal");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View("Zones", new EnterpriseZonesViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var safeUserId = identityResult.Value.UserId;
        var normalizedPage = NormalizePage(page);
        var normalizedPageSize = NormalizePageSize(pageSize);
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim();

        var zonesTask = apiClient.GetZonesPagedAsync(
            new ZonePagedApiQuery
            {
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                Search = normalizedSearch,
                Status = normalizedStatus,
                SortBy = sortBy,
                SortDir = sortDir,
            },
            cancellationToken);

        var adminsTask = apiClient.GetUsersPagedAsync(
            new UserPagedApiQuery
            {
                Role = "ZoneAdmin",
                Page = 1,
                PageSize = 100,
                SortBy = "fullName",
                SortDir = "asc",
            },
            cancellationToken);

        await Task.WhenAll(zonesTask, adminsTask);
        var zonesResult = zonesTask.Result;
        var adminsResult = adminsTask.Result;

        var selectedAdminId = formInput?.AdminUserId;
        var adminOptions = new List<SelectOptionViewModel>
        {
            new("", "Select a Zone Admin", !selectedAdminId.HasValue),
        };
        if (adminsResult.IsSuccess && adminsResult.Value is not null)
        {
            foreach (var admin in adminsResult.Value.Items)
            {
                var label = string.IsNullOrWhiteSpace(admin.ZoneName)
                    ? admin.FullName
                    : $"{admin.FullName} ({admin.ZoneName})";
                adminOptions.Add(new SelectOptionViewModel(
                    admin.UserId.ToString(CultureInfo.InvariantCulture),
                    label,
                    selectedAdminId == admin.UserId));
            }
        }

        var statusOptions = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(normalizedStatus)),
            new("Active", "Active", string.Equals(normalizedStatus, "Active", StringComparison.OrdinalIgnoreCase)),
            new("Deactivated", "Deactivated", string.Equals(normalizedStatus, "Deactivated", StringComparison.OrdinalIgnoreCase)),
        };

        var resetUrl = Url.Action(nameof(Zones), new { userId = safeUserId }) ?? "/Enterprise/Zones";

        if (!zonesResult.IsSuccess || zonesResult.Value is null)
        {
            return View("Zones", new EnterpriseZonesViewModel
            {
                Identity = identityResult.Value,
                ZonesError = zonesResult.ErrorMessage ?? "Unable to load zones.",
                Header = header,
                Search = normalizedSearch,
                Status = normalizedStatus,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                ResetUrl = resetUrl,
                StatusOptions = statusOptions,
                PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
                ZoneAdminOptions = adminOptions,
                FormInput = formInput ?? new ZonePreviewFormInput(),
                FormErrors = formErrors ?? new Dictionary<string, string>(),
                OpenFormModal = openFormModal,
                PreviewNotice = previewNotice,
            });
        }

        var paged = zonesResult.Value;
        var currentListUrl = Url.Action(nameof(Zones), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            status = normalizedStatus,
            sortBy,
            sortDir,
            page = paged.Page,
            pageSize = paged.PageSize,
        });

        string ZoneSortUrl(string col) => Url.Action(nameof(Zones), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            status = normalizedStatus,
            sortBy = col,
            sortDir = NextSortDir(sortBy, sortDir, col),
            page = 1,
            pageSize = normalizedPageSize,
        }) ?? "#";

        string ZonePageUrl(int targetPage) => Url.Action(nameof(Zones), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            status = normalizedStatus,
            sortBy,
            sortDir,
            page = targetPage,
            pageSize = normalizedPageSize,
        }) ?? "#";

        var table = new DataTableViewModel
        {
            Caption = "Distribution zones",
            Columns =
            [
                new("zoneId", "ID", Sortable: true, SortUrl: ZoneSortUrl("zoneId"), SortDirection: ActiveSortDir(sortBy, sortDir, "zoneId")),
                new("zoneName", "Zone Name", Sortable: true, SortUrl: ZoneSortUrl("zoneName"), SortDirection: ActiveSortDir(sortBy, sortDir, "zoneName")),
                new("adminName", "Zone Admin"),
                new("meterCount", "Meters", Sortable: true, SortUrl: ZoneSortUrl("meterCount"), SortDirection: ActiveSortDir(sortBy, sortDir, "meterCount")),
                new("customerCount", "Customers", Sortable: true, SortUrl: ZoneSortUrl("customerCount"), SortDirection: ActiveSortDir(sortBy, sortDir, "customerCount")),
                new("status", "Status", Sortable: true, SortUrl: ZoneSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
            ],
            Rows = paged.Items.Select(z =>
            {
                var isActive = string.Equals(z.Status, "Active", StringComparison.OrdinalIgnoreCase);
                var toggleLabel = isActive ? "Deactivate" : "Activate";
                var viewUrl = Url.Action(nameof(ZoneDetails), new
                {
                    id = z.ZoneId,
                    userId = safeUserId,
                    returnUrl = currentListUrl,
                }) ?? "#";

                return new DataTableRowViewModel(
                    z.ZoneId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["zoneId"] = new(z.ZoneId.ToString(CultureInfo.InvariantCulture)),
                        ["zoneName"] = new(z.ZoneName),
                        ["adminName"] = new(string.IsNullOrWhiteSpace(z.AdminName) ? "Unassigned" : z.AdminName),
                        ["meterCount"] = new(z.MeterCount.ToString("N0", CultureInfo.InvariantCulture)),
                        ["customerCount"] = new(z.CustomerCount.ToString("N0", CultureInfo.InvariantCulture)),
                        ["status"] = new(z.Status, z.Status),
                    },
                    [
                        new("View", viewUrl, Icon: "eye"),
                        new("Edit", "#", DialogTarget: "zone-form-modal", Icon: "pencil", DataAttributes: new Dictionary<string, string>
                        {
                            ["zone-edit-id"] = z.ZoneId.ToString(CultureInfo.InvariantCulture),
                            ["zone-name"] = z.ZoneName,
                            ["zone-admin-id"] = z.AdminUserId?.ToString(CultureInfo.InvariantCulture) ?? "",
                            ["zone-location"] = z.Location ?? "",
                            ["zone-pincode"] = z.Pincode ?? "",
                            ["zone-description"] = z.Description ?? "",
                        }),
                        new(toggleLabel, "#", Variant: isActive ? "destructive" : null, DialogTarget: "zone-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                        {
                            ["zone-toggle-name"] = z.ZoneName,
                            ["zone-toggle-action"] = toggleLabel,
                        }),
                    ]);
            }).ToArray(),
            EmptyTitle = "No zones match the current filters",
            EmptyDescription = "Try clearing the search term or status filter.",
            Pagination = BuildPagination(paged, ZonePageUrl),
        };

        return View("Zones", new EnterpriseZonesViewModel
        {
            Identity = identityResult.Value,
            Header = header,
            Search = normalizedSearch,
            Status = normalizedStatus,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount,
            ResetUrl = resetUrl,
            ZonesTable = table,
            StatusOptions = statusOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            ZoneAdminOptions = adminOptions,
            FormInput = formInput ?? new ZonePreviewFormInput(),
            FormErrors = formErrors ?? new Dictionary<string, string>(),
            OpenFormModal = openFormModal,
            PreviewNotice = previewNotice,
        });
    }

    private static int NormalizePage(int page) => page < 1 ? 1 : page;

    private static int NormalizePageSize(int pageSize) => pageSize is 10 or 25 or 50 ? pageSize : 10;

    private static IReadOnlyList<SelectOptionViewModel> BuildPageSizeOptions(int selected) =>
    [
        new("10", "10 / page", selected == 10),
        new("25", "25 / page", selected == 25),
        new("50", "50 / page", selected == 50),
    ];

    private static string NextSortDir(string? currentSortBy, string? currentSortDir, string targetColumn)
    {
        if (string.Equals(currentSortBy, targetColumn, StringComparison.OrdinalIgnoreCase))
        {
            return string.Equals(currentSortDir, "desc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
        }

        return "asc";
    }

    private static string? ActiveSortDir(string? currentSortBy, string? currentSortDir, string targetColumn)
    {
        if (!string.Equals(currentSortBy, targetColumn, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return string.Equals(currentSortDir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
    }

    private static PaginationViewModel? BuildPagination<T>(PagedApiResponse<T> paged, Func<int, string> pageUrlBuilder)
    {
        if (paged.TotalPages <= 0)
        {
            return null;
        }

        var links = Enumerable.Range(1, paged.TotalPages)
            .Select(p => new PaginationLinkViewModel(p, pageUrlBuilder(p), p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            paged.Page,
            paged.PageSize,
            paged.TotalCount,
            links,
            paged.HasPrevious ? pageUrlBuilder(paged.Page - 1) : null,
            paged.HasNext ? pageUrlBuilder(paged.Page + 1) : null);
    }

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
