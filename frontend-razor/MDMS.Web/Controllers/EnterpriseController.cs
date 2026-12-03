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
    public Task<IActionResult> Meters(
        int userId,
        string? search = null,
        int? zoneId = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        int? detailMeterId = null,
        CancellationToken cancellationToken = default)
        => BuildMetersViewAsync(
            userId,
            search,
            zoneId,
            status,
            sortBy,
            sortDir,
            page,
            pageSize,
            detailMeterId,
            formInput: null,
            formErrors: null,
            openEditModal: false,
            previewNotice: null,
            cancellationToken);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateMeterPreview(
        int userId,
        [Bind(Prefix = "FormInput")] MeterPreviewFormInput formInput,
        string? search = null,
        int? zoneId = null,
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

            return await BuildMetersViewAsync(
                userId,
                search,
                zoneId,
                status,
                sortBy,
                sortDir,
                page,
                pageSize,
                detailMeterId: null,
                formInput,
                errors,
                openEditModal: true,
                previewNotice: null,
                cancellationToken);
        }

        var notice = $"Edit Meter validation passed for \"{formInput.MeterNumber.Trim()}\". Phase 1 preview only — no meter was modified.";
        return await BuildMetersViewAsync(
            userId,
            search,
            zoneId,
            status,
            sortBy,
            sortDir,
            page,
            pageSize,
            detailMeterId: null,
            formInput: new MeterPreviewFormInput(),
            formErrors: null,
            openEditModal: false,
            previewNotice: notice,
            cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Users(
        int userId,
        string? tab = "admins",
        string? search = null,
        string? role = null,
        int? zoneId = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        int? year = null,
        int? detailUserId = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "users", cancellationToken);
        var header = new PageHeaderViewModel(
            "User & Role Management",
            "Review platform administrators, zone-scoped consumers, and historical user status trends.",
            "Enterprise Administration");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new EnterpriseUsersViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var safeUserId = identityResult.Value.UserId;
        var activeTab = string.Equals(tab, "consumers", StringComparison.OrdinalIgnoreCase) ? "consumers" : "admins";
        var effectiveRole = activeTab == "consumers"
            ? "Consumer"
            : string.Equals(role, "EnterpriseAdmin", StringComparison.OrdinalIgnoreCase)
                ? "EnterpriseAdmin"
                : "ZoneAdmin";
        var effectiveZoneId = effectiveRole == "EnterpriseAdmin" ? null : zoneId;

        var normalizedPage = NormalizePage(page);
        var normalizedPageSize = NormalizePageSize(pageSize);
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        var selectedYear = year is >= 2000 and <= 2100 ? year.Value : 2026;

        var zonesTask = apiClient.GetZonesAsync(cancellationToken);
        var usersTask = apiClient.GetUsersPagedAsync(
            new UserPagedApiQuery
            {
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                Search = normalizedSearch,
                Role = effectiveRole,
                ZoneId = effectiveZoneId,
                Status = normalizedStatus,
                SortBy = sortBy,
                SortDir = sortDir,
            },
            cancellationToken);
        var analyticsTask = apiClient.GetUserStatusAnalyticsAsync(selectedYear, role: null, cancellationToken);
        var detailTask = detailUserId is > 0
            ? apiClient.GetUserDetailsAsync(detailUserId.Value, cancellationToken)
            : null;

        if (detailTask is not null)
        {
            await Task.WhenAll(zonesTask, usersTask, analyticsTask, detailTask);
        }
        else
        {
            await Task.WhenAll(zonesTask, usersTask, analyticsTask);
        }

        var zonesResult = zonesTask.Result;
        var usersResult = usersTask.Result;
        var analyticsResult = analyticsTask.Result;
        var detailResult = detailTask?.Result;

        var tabs = new TabsViewModel(
            "User populations",
            [
                new("admins", "Admins", Url.Action(nameof(Users), new { userId = safeUserId, tab = "admins", year = selectedYear }) ?? "#", activeTab == "admins"),
                new("consumers", "Consumers", Url.Action(nameof(Users), new { userId = safeUserId, tab = "consumers", year = selectedYear }) ?? "#", activeTab == "consumers"),
            ]);

        var adminRoleOptions = new List<SelectOptionViewModel>
        {
            new("ZoneAdmin", "Zone Admins", effectiveRole == "ZoneAdmin"),
            new("EnterpriseAdmin", "Enterprise Admins", effectiveRole == "EnterpriseAdmin"),
        };

        var zoneOptions = new List<SelectOptionViewModel>
        {
            new("", "All zones", !effectiveZoneId.HasValue),
        };
        if (zonesResult.IsSuccess && zonesResult.Value is not null)
        {
            foreach (var z in zonesResult.Value.OrderBy(z => z.ZoneName))
            {
                zoneOptions.Add(new SelectOptionViewModel(
                    z.ZoneId.ToString(CultureInfo.InvariantCulture),
                    z.ZoneName,
                    effectiveZoneId == z.ZoneId));
            }
        }

        var statusOptions = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(normalizedStatus)),
            new("Active", "Active", string.Equals(normalizedStatus, "Active", StringComparison.OrdinalIgnoreCase)),
            new("Pending", "Pending", string.Equals(normalizedStatus, "Pending", StringComparison.OrdinalIgnoreCase)),
            new("Deactivated", "Deactivated", string.Equals(normalizedStatus, "Deactivated", StringComparison.OrdinalIgnoreCase)),
        };

        var analytics = analyticsResult.IsSuccess ? analyticsResult.Value : null;
        var availableYears = analytics?.AvailableYears?.Count > 0
            ? analytics.AvailableYears.OrderByDescending(y => y).ToArray()
            : [2026, 2025, 2024];
        var yearOptions = availableYears.Select(y => new SelectOptionViewModel(
            y.ToString(CultureInfo.InvariantCulture),
            y.ToString(CultureInfo.InvariantCulture),
            y == selectedYear)).ToList();
        if (!availableYears.Contains(selectedYear))
        {
            yearOptions.Insert(0, new SelectOptionViewModel(
                selectedYear.ToString(CultureInfo.InvariantCulture),
                selectedYear.ToString(CultureInfo.InvariantCulture),
                true));
        }

        ChartCardViewModel? statusDonutChart = null;
        var hasAnalyticsData = analytics is not null && analytics.HasData && analytics.TotalUsers > 0;
        if (hasAnalyticsData && analytics is not null)
        {
            var statusSegments = new List<(string Label, decimal Count, string ColorToken)>
            {
                ("Active", analytics.ActiveUsers, "--chart-2"),
                ("Deactivated", analytics.DeactivatedUsers, "--chart-1"),
            };
            if (analytics.PendingUsers > 0)
            {
                statusSegments.Add(("Pending", analytics.PendingUsers, "--chart-3"));
            }

            var chartLabels = statusSegments.Select(s => s.Label).ToArray();
            var chartValues = statusSegments.Select(s => s.Count).ToArray();
            var pointColorTokens = statusSegments.Select(s => s.ColorToken).ToArray();

            var breakdownParts = new List<string>
            {
                $"{analytics.ActiveUsers:N0} active",
                $"{analytics.DeactivatedUsers:N0} deactivated",
            };
            if (analytics.PendingUsers > 0)
            {
                breakdownParts.Add($"{analytics.PendingUsers:N0} pending");
            }

            statusDonutChart = new ChartCardViewModel(
                CanvasId: "enterprise-user-status-donut",
                Title: $"User Status Distribution ({analytics.Year})",
                Subtitle: $"All platform users in {analytics.Year} · {analytics.TotalUsers:N0} total ({string.Join(" · ", breakdownParts)})",
                AccessibleDescription: $"Doughnut chart of active and deactivated users across all roles in {analytics.Year}.",
                Chart: new ChartConfigViewModel(
                    Type: "doughnut",
                    Labels: chartLabels,
                    Datasets: [new ChartDatasetViewModel("Users", chartValues, PointColorTokens: pointColorTokens)],
                    Unit: "users",
                    ShowLegend: true));
        }

        string? usersError = usersResult.IsSuccess && usersResult.Value is not null
            ? null
            : usersResult.ErrorMessage ?? "Unable to load users.";
        var totalCount = usersResult.Value?.TotalCount ?? 0;

        string UserSortUrl(string col) => Url.Action(nameof(Users), new
        {
            userId = safeUserId,
            tab = activeTab,
            search = normalizedSearch,
            role = activeTab == "admins" ? effectiveRole : null,
            zoneId = effectiveZoneId,
            status = normalizedStatus,
            sortBy = col,
            sortDir = NextSortDir(sortBy, sortDir, col),
            page = 1,
            pageSize = normalizedPageSize,
            year = selectedYear,
        }) ?? "#";

        string UserPageUrl(int targetPage) => Url.Action(nameof(Users), new
        {
            userId = safeUserId,
            tab = activeTab,
            search = normalizedSearch,
            role = activeTab == "admins" ? effectiveRole : null,
            zoneId = effectiveZoneId,
            status = normalizedStatus,
            sortBy,
            sortDir,
            page = targetPage,
            pageSize = normalizedPageSize,
            year = selectedYear,
        }) ?? "#";

        var usersTable = new DataTableViewModel
        {
            Caption = activeTab == "admins" ? "Enterprise and zone administrators" : "Registered consumers",
            Columns =
            [
                new("userId", "ID", Sortable: true, SortUrl: UserSortUrl("userId"), SortDirection: ActiveSortDir(sortBy, sortDir, "userId")),
                new("fullName", "Name", Sortable: true, SortUrl: UserSortUrl("fullName"), SortDirection: ActiveSortDir(sortBy, sortDir, "fullName")),
                new("email", "Email", Sortable: true, SortUrl: UserSortUrl("email"), SortDirection: ActiveSortDir(sortBy, sortDir, "email")),
                new("role", "Role", Sortable: true, SortUrl: UserSortUrl("role"), SortDirection: ActiveSortDir(sortBy, sortDir, "role")),
                new("zoneName", "Zone", Sortable: true, SortUrl: UserSortUrl("zoneName"), SortDirection: ActiveSortDir(sortBy, sortDir, "zoneName")),
                new("status", "Status", Sortable: true, SortUrl: UserSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
            ],
            Rows = (usersResult.Value?.Items ?? []).Select(u =>
            {
                var zoneDisplay = string.IsNullOrWhiteSpace(u.ZoneName)
                    ? (string.Equals(u.Role, "EnterpriseAdmin", StringComparison.OrdinalIgnoreCase) ? "Enterprise" : "—")
                    : u.ZoneName;
                var detailUrl = Url.Action(nameof(Users), new
                {
                    userId = safeUserId,
                    tab = activeTab,
                    search = normalizedSearch,
                    role = activeTab == "admins" ? effectiveRole : null,
                    zoneId = effectiveZoneId,
                    status = normalizedStatus,
                    sortBy,
                    sortDir,
                    page = usersResult.Value?.Page ?? normalizedPage,
                    pageSize = normalizedPageSize,
                    year = selectedYear,
                    detailUserId = u.UserId,
                }) ?? "#";

                return new DataTableRowViewModel(
                    u.UserId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["userId"] = new(u.UserId.ToString(CultureInfo.InvariantCulture)),
                        ["fullName"] = new(u.FullName),
                        ["email"] = new(u.Email),
                        ["role"] = new(u.Role),
                        ["zoneName"] = new(zoneDisplay),
                        ["status"] = new(u.Status, u.Status),
                    },
                    [
                        new("View Details", detailUrl, Icon: "eye"),
                    ]);
            }).ToArray(),
            EmptyTitle = "No users match the current filters",
            EmptyDescription = "Try adjusting the search term, role, zone, or status filter.",
            Pagination = usersResult.Value is not null ? BuildPagination(usersResult.Value, UserPageUrl) : null,
        };

        var closeDetailUrl = Url.Action(nameof(Users), new
        {
            userId = safeUserId,
            tab = activeTab,
            search = normalizedSearch,
            role = activeTab == "admins" ? effectiveRole : null,
            zoneId = effectiveZoneId,
            status = normalizedStatus,
            sortBy,
            sortDir,
            page = usersResult.Value?.Page ?? normalizedPage,
            pageSize = normalizedPageSize,
            year = selectedYear,
        }) ?? "#";

        return View(new EnterpriseUsersViewModel
        {
            Identity = identityResult.Value,
            UsersError = usersError,
            AnalyticsError = analyticsResult.IsSuccess ? null : (analyticsResult.ErrorMessage ?? "Unable to load user status analytics."),
            Header = header,
            ActiveTab = activeTab,
            Tabs = tabs,
            Search = normalizedSearch,
            Role = effectiveRole,
            ZoneId = effectiveZoneId,
            Status = normalizedStatus,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = usersResult.Value?.Page ?? normalizedPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount,
            ResetUrl = Url.Action(nameof(Users), new { userId = safeUserId, tab = activeTab, year = selectedYear }) ?? "#",
            UsersTable = usersTable,
            AdminRoleOptions = adminRoleOptions,
            ZoneOptions = zoneOptions,
            StatusOptions = statusOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            SelectedYear = selectedYear,
            YearOptions = yearOptions,
            StatusAnalytics = analytics,
            StatusDonutChart = statusDonutChart,
            HasAnalyticsData = hasAnalyticsData,
            SelectedUserDetail = detailResult is { IsSuccess: true } ? detailResult.Value : null,
            UserDetailError = detailResult is { IsSuccess: false } ? detailResult.ErrorMessage : null,
            CloseDetailUrl = closeDetailUrl,
        });
    }

    [HttpGet]
    public async Task<IActionResult> Reports(
        int userId,
        string? timeRange = "Month",
        int? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "reports", cancellationToken);
        var header = new PageHeaderViewModel(
            "Reports & Analytics",
            "Compare electricity consumption between zones across reporting periods.",
            "Enterprise");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new EnterpriseReportsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var safeUserId = identityResult.Value.UserId;
        var effectiveZoneId = zoneId is > 0 ? zoneId : null;

        var rawRange = string.IsNullOrWhiteSpace(timeRange) ? "Month" : timeRange.Trim();
        var allowedRanges = new[] { "Day", "Week", "Month", "Year" };
        var normalizedRange = allowedRanges.FirstOrDefault(r => string.Equals(r, rawRange, StringComparison.OrdinalIgnoreCase))
            ?? "Month";

        var zonesTask = apiClient.GetZonesPagedAsync(
            new ZonePagedApiQuery
            {
                Page = 1,
                PageSize = 100,
                SortBy = "zoneName",
                SortDir = "asc",
            },
            cancellationToken);

        Task<ApiReadResult<ZoneComparisonReportApiResponse>> reportTask;
        if (string.Equals(normalizedRange, "Day", StringComparison.OrdinalIgnoreCase))
        {
            reportTask = GetDailyZoneComparisonReportAsync(cancellationToken);
        }
        else
        {
            reportTask = apiClient.GetZoneComparisonReportAsync(
                normalizedRange,
                null,
                null,
                cancellationToken);
        }

        await Task.WhenAll(zonesTask, reportTask);

        var zonesResult = zonesTask.Result;
        var reportResult = reportTask.Result;

        var allZones = zonesResult.IsSuccess && zonesResult.Value is not null
            ? zonesResult.Value.Items
            : [];

        var zoneOptions = new List<SelectOptionViewModel>
        {
            new("", "All Zones", !effectiveZoneId.HasValue),
        };
        foreach (var z in allZones)
        {
            zoneOptions.Add(new SelectOptionViewModel(
                z.ZoneId.ToString(CultureInfo.InvariantCulture),
                z.ZoneName,
                effectiveZoneId == z.ZoneId));
        }

        var selectedZoneObj = effectiveZoneId.HasValue
            ? allZones.FirstOrDefault(z => z.ZoneId == effectiveZoneId.Value)
            : null;
        var selectedZoneLabel = selectedZoneObj?.ZoneName ?? "All Zones";

        var periodLinks = allowedRanges
            .Select(range => new PeriodLinkViewModel(
                range,
                range,
                Url.Action(nameof(Reports), new { userId = safeUserId, timeRange = range, zoneId = effectiveZoneId }) ?? "#",
                string.Equals(normalizedRange, range, StringComparison.OrdinalIgnoreCase)))
            .ToArray();

        string? zonesError = zonesResult.IsSuccess && zonesResult.Value is not null
            ? null
            : zonesResult.ErrorMessage ?? "Unable to load zone population data.";

        string? reportError = reportResult.IsSuccess && reportResult.Value is not null
            ? null
            : reportResult.ErrorMessage ?? "Unable to load zone comparison report.";

        var report = reportResult.IsSuccess ? reportResult.Value : null;
        var selectedReportZones = report is not null
            ? (effectiveZoneId.HasValue
                ? report.Zones.Where(z => z.ZoneId == effectiveZoneId.Value).ToArray()
                : report.Zones.ToArray())
            : [];

        var selectedZoneItems = effectiveZoneId.HasValue
            ? allZones.Where(z => z.ZoneId == effectiveZoneId.Value).ToArray()
            : allZones.ToArray();

        var hasComparisonData = report is not null && report.HasData && selectedReportZones.Any(z => z.HasData);
        var totalCurrentKwh = selectedReportZones.Where(z => z.HasData).Sum(z => z.CurrentTotalKwh);
        var totalPreviousKwh = selectedReportZones.Where(z => z.HasData).Sum(z => z.PreviousTotalKwh);
        decimal? aggregateChangePct = totalPreviousKwh > 0m
            ? ((totalCurrentKwh - totalPreviousKwh) / totalPreviousKwh) * 100m
            : null;

        var totalMeters = selectedZoneItems.Sum(z => z.MeterCount);
        var totalConsumers = selectedZoneItems.Sum(z => z.CustomerCount);

        var unit = report?.Unit ?? "kWh";
        var scopeCaption = effectiveZoneId.HasValue ? selectedZoneLabel : "all zones";

        var kpiCards = new List<StatCardViewModel>
        {
            new(
                "Total Consumption",
                reportError is not null
                    ? "—"
                    : hasComparisonData
                        ? $"{totalCurrentKwh.ToString("N2", CultureInfo.InvariantCulture)} {unit}"
                        : $"0.00 {unit}",
                $"{normalizedRange} period · {scopeCaption}"),
            new(
                "Consumption Change",
                reportError is not null
                    ? "—"
                    : aggregateChangePct.HasValue
                        ? $"{(aggregateChangePct.Value >= 0 ? "+" : "")}{aggregateChangePct.Value.ToString("N2", CultureInfo.InvariantCulture)}%"
                        : "—",
                aggregateChangePct.HasValue || reportError is not null
                    ? "Compared with previous period"
                    : "No previous-period baseline"),
            new(
                "Total Meters",
                zonesError is not null ? "—" : totalMeters.ToString("N0", CultureInfo.InvariantCulture),
                $"Deployed in {scopeCaption}"),
            new(
                "Total Consumers",
                zonesError is not null ? "—" : totalConsumers.ToString("N0", CultureInfo.InvariantCulture),
                $"Registered in {scopeCaption}"),
        };

        string? currentPeriodDisplay = null;
        string? comparisonPeriodDisplay = null;
        var missingDataZones = Array.Empty<string>();
        ChartCardViewModel? comparisonChart = null;
        IReadOnlyList<ZoneConsumptionComparisonRowViewModel> comparisonRows = [];

        if (report is not null)
        {
            currentPeriodDisplay = report.From == report.To
                ? $"{report.From:dd MMM yyyy}"
                : $"{report.From:dd MMM yyyy} – {report.To:dd MMM yyyy}";
            comparisonPeriodDisplay = report.PreviousFrom == report.PreviousTo
                ? $"{report.PreviousFrom:dd MMM yyyy}"
                : $"{report.PreviousFrom:dd MMM yyyy} – {report.PreviousTo:dd MMM yyyy}";

            missingDataZones = selectedReportZones.Where(z => !z.HasData).Select(z => z.ZoneName).ToArray();

            if (hasComparisonData)
            {
                var labels = selectedReportZones.Select(z => z.ZoneName).ToArray();
                var currentValues = selectedReportZones.Select(z => z.HasData ? z.CurrentTotalKwh : 0m).ToArray();
                var previousValues = selectedReportZones.Select(z => z.HasData ? z.PreviousTotalKwh : 0m).ToArray();

                comparisonChart = new ChartCardViewModel(
                    CanvasId: "enterprise-zone-comparison-chart",
                    Title: "Zone-wise Consumption",
                    Subtitle: $"{normalizedRange} · {currentPeriodDisplay} vs {comparisonPeriodDisplay}",
                    AccessibleDescription: $"Grouped bar chart comparing current ({currentPeriodDisplay}) and previous ({comparisonPeriodDisplay}) electricity consumption across {selectedReportZones.Length} zone(s) in {unit}.",
                    Chart: new ChartConfigViewModel(
                        Type: "bar",
                        Labels: labels,
                        Datasets:
                        [
                            new ChartDatasetViewModel($"Current period ({currentPeriodDisplay})", currentValues, ColorToken: "--chart-2"),
                            new ChartDatasetViewModel($"Previous period ({comparisonPeriodDisplay})", previousValues, ColorToken: "--chart-5"),
                        ],
                        Unit: unit,
                        Stacked: false,
                        ShowLegend: true));
            }

            comparisonRows = selectedReportZones.Select(z =>
            {
                if (!z.HasData)
                {
                    return new ZoneConsumptionComparisonRowViewModel(
                        z.ZoneId,
                        z.ZoneName,
                        "No data",
                        "—",
                        "—",
                        null,
                        false);
                }

                decimal? rowChangePct = z.PreviousTotalKwh > 0m
                    ? ((z.CurrentTotalKwh - z.PreviousTotalKwh) / z.PreviousTotalKwh) * 100m
                    : null;

                var changeText = rowChangePct.HasValue
                    ? $"{(rowChangePct.Value >= 0 ? "+" : "")}{rowChangePct.Value.ToString("N2", CultureInfo.InvariantCulture)}%"
                    : "—";

                return new ZoneConsumptionComparisonRowViewModel(
                    z.ZoneId,
                    z.ZoneName,
                    $"{z.CurrentTotalKwh.ToString("N2", CultureInfo.InvariantCulture)} {unit}",
                    $"{z.PreviousTotalKwh.ToString("N2", CultureInfo.InvariantCulture)} {unit}",
                    changeText,
                    rowChangePct.HasValue ? rowChangePct.Value >= 0m : null,
                    true);
            }).ToArray();
        }

        var meterDistribution = selectedZoneItems.Select(z => new ZoneDistributionItemViewModel(
            z.ZoneId,
            z.ZoneName,
            z.MeterCount,
            totalMeters > 0 ? Math.Round((decimal)z.MeterCount / totalMeters * 100m, 2) : 0m)).ToArray();

        var consumerDistribution = selectedZoneItems.Select(z => new ZoneDistributionItemViewModel(
            z.ZoneId,
            z.ZoneName,
            z.CustomerCount,
            totalConsumers > 0 ? Math.Round((decimal)z.CustomerCount / totalConsumers * 100m, 2) : 0m)).ToArray();

        return View(new EnterpriseReportsViewModel
        {
            Identity = identityResult.Value,
            Header = header,
            ReportError = reportError,
            ZonesError = zonesError,
            ZoneId = effectiveZoneId,
            SelectedZoneLabel = selectedZoneLabel,
            ZoneOptions = zoneOptions,
            SelectedTimeRange = normalizedRange,
            PeriodLinks = periodLinks,
            SelectedPeriodDisplay = currentPeriodDisplay,
            ComparisonPeriodDisplay = comparisonPeriodDisplay,
            KpiCards = kpiCards,
            ComparisonChart = comparisonChart,
            HasComparisonData = hasComparisonData,
            MissingDataZones = missingDataZones,
            ComparisonRows = comparisonRows,
            MeterDistribution = meterDistribution,
            ConsumerDistribution = consumerDistribution,
        });
    }

    private async Task<ApiReadResult<ZoneComparisonReportApiResponse>> GetDailyZoneComparisonReportAsync(
        CancellationToken cancellationToken)
    {
        var anchorResult = await apiClient.GetZoneComparisonReportAsync("Week", null, null, cancellationToken);
        if (!anchorResult.IsSuccess || anchorResult.Value is null)
        {
            return anchorResult;
        }

        var anchorDate = anchorResult.Value.To;
        return await apiClient.GetZoneComparisonReportAsync("Week", anchorDate, anchorDate, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(
        int userId,
        string? search = null,
        int? zoneId = null,
        string? severity = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "alerts", cancellationToken);
        var header = new PageHeaderViewModel(
            "Alerts",
            "Monitor alerts and incidents across all distribution zones.",
            "Enterprise Monitoring");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new EnterpriseAlertsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var safeUserId = identityResult.Value.UserId;
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var effectiveZoneId = zoneId is > 0 ? zoneId : null;
        var normalizedSeverity = string.IsNullOrWhiteSpace(severity) ? null : severity.Trim();
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = pageSize is 10 or 25 or 50 ? pageSize : 10;
        var effectiveSortBy = string.IsNullOrWhiteSpace(sortBy) ? "createdAt" : sortBy.Trim();
        var effectiveSortDir = string.IsNullOrWhiteSpace(sortDir) ? "desc" : sortDir.Trim();

        var zonesTask = apiClient.GetZonesAsync(cancellationToken);
        var alertsTask = apiClient.GetAlertsPagedAsync(
            new AlertPagedApiQuery
            {
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                Search = normalizedSearch,
                ZoneId = effectiveZoneId,
                Severity = normalizedSeverity,
                Status = normalizedStatus,
                SortBy = effectiveSortBy,
                SortDir = effectiveSortDir,
            },
            cancellationToken);

        await Task.WhenAll(zonesTask, alertsTask);

        var zonesResult = zonesTask.Result;
        var alertsResult = alertsTask.Result;

        var zoneOptions = new List<SelectOptionViewModel>
        {
            new("", "All zones", !effectiveZoneId.HasValue),
        };
        if (zonesResult.IsSuccess && zonesResult.Value is not null)
        {
            foreach (var z in zonesResult.Value.OrderBy(z => z.ZoneName))
            {
                zoneOptions.Add(new SelectOptionViewModel(
                    z.ZoneId.ToString(CultureInfo.InvariantCulture),
                    z.ZoneName,
                    effectiveZoneId == z.ZoneId));
            }
        }

        var severityOptions = new List<SelectOptionViewModel>
        {
            new("", "All severities", string.IsNullOrWhiteSpace(normalizedSeverity)),
            new("Critical", "Critical", string.Equals(normalizedSeverity, "Critical", StringComparison.OrdinalIgnoreCase)),
            new("Warning", "Warning", string.Equals(normalizedSeverity, "Warning", StringComparison.OrdinalIgnoreCase)),
            new("Info", "Info", string.Equals(normalizedSeverity, "Info", StringComparison.OrdinalIgnoreCase)),
        };

        var statusOptions = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(normalizedStatus)),
            new("Open", "Open", string.Equals(normalizedStatus, "Open", StringComparison.OrdinalIgnoreCase)),
            new("Acknowledged", "Acknowledged", string.Equals(normalizedStatus, "Acknowledged", StringComparison.OrdinalIgnoreCase)),
            new("Resolved", "Resolved", string.Equals(normalizedStatus, "Resolved", StringComparison.OrdinalIgnoreCase)),
        };

        var resetUrl = Url.Action(nameof(Alerts), new { userId = safeUserId }) ?? "/Enterprise/Alerts";
        string? alertsError = alertsResult.IsSuccess && alertsResult.Value is not null
            ? null
            : alertsResult.ErrorMessage ?? "Unable to load alerts.";

        var currentPage = alertsResult.Value?.Page ?? normalizedPage;
        var totalCount = alertsResult.Value?.TotalCount ?? 0;

        string AlertSortUrl(string col) => Url.Action(nameof(Alerts), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            zoneId = effectiveZoneId,
            severity = normalizedSeverity,
            status = normalizedStatus,
            sortBy = col,
            sortDir = NextSortDir(effectiveSortBy, effectiveSortDir, col),
            page = 1,
            pageSize = normalizedPageSize,
        }) ?? "#";

        string AlertPageUrl(int targetPage) => Url.Action(nameof(Alerts), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            zoneId = effectiveZoneId,
            severity = normalizedSeverity,
            status = normalizedStatus,
            sortBy = effectiveSortBy,
            sortDir = effectiveSortDir,
            page = targetPage,
            pageSize = normalizedPageSize,
        }) ?? "#";

        var alertsTable = new DataTableViewModel
        {
            Caption = "Enterprise alerts across all distribution zones",
            Columns =
            [
                new("alertId", "ID", Sortable: true, SortUrl: AlertSortUrl("alertId"), SortDirection: ActiveSortDir(effectiveSortBy, effectiveSortDir, "alertId")),
                new("title", "Alert", Sortable: true, SortUrl: AlertSortUrl("title"), SortDirection: ActiveSortDir(effectiveSortBy, effectiveSortDir, "title")),
                new("zoneName", "Zone", Sortable: true, SortUrl: AlertSortUrl("zoneName"), SortDirection: ActiveSortDir(effectiveSortBy, effectiveSortDir, "zoneName")),
                new("meterNumber", "Meter"),
                new("severity", "Severity", Sortable: true, SortUrl: AlertSortUrl("severity"), SortDirection: ActiveSortDir(effectiveSortBy, effectiveSortDir, "severity")),
                new("status", "Status", Sortable: true, SortUrl: AlertSortUrl("status"), SortDirection: ActiveSortDir(effectiveSortBy, effectiveSortDir, "status")),
                new("createdAt", "Created", Sortable: true, SortUrl: AlertSortUrl("createdAt"), SortDirection: ActiveSortDir(effectiveSortBy, effectiveSortDir, "createdAt")),
            ],
            Rows = (alertsResult.Value?.Items ?? []).Select(a =>
            {
                var createdIst = FormatIstTimestamp(a.CreatedAt);
                var meterDisplay = string.IsNullOrWhiteSpace(a.MeterNumber) ? "—" : a.MeterNumber;
                var descriptionDisplay = string.IsNullOrWhiteSpace(a.Description) ? "No additional description provided." : a.Description;

                return new DataTableRowViewModel(
                    a.AlertId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["alertId"] = new($"#{a.AlertId}"),
                        ["title"] = new(a.Title),
                        ["zoneName"] = new(a.ZoneName),
                        ["meterNumber"] = new(meterDisplay),
                        ["severity"] = new(a.Severity, a.Severity),
                        ["status"] = new(a.Status, a.Status),
                        ["createdAt"] = new(createdIst),
                    },
                    [
                        new("View Details", "#", DialogTarget: "alert-details-modal", Icon: "eye", DataAttributes: new Dictionary<string, string>
                        {
                            ["alert-id"] = $"#{a.AlertId}",
                            ["alert-title"] = a.Title,
                            ["alert-description"] = descriptionDisplay,
                            ["alert-zone"] = a.ZoneName,
                            ["alert-meter"] = meterDisplay,
                            ["alert-severity"] = a.Severity,
                            ["alert-status"] = a.Status,
                            ["alert-created"] = createdIst,
                        }),
                    ]);
            }).ToArray(),
            EmptyTitle = "No alerts match the current filters",
            EmptyDescription = "Try clearing the search term, zone, severity, or status filter.",
            Pagination = alertsResult.Value is not null ? BuildPagination(alertsResult.Value, AlertPageUrl) : null,
        };

        return View(new EnterpriseAlertsViewModel
        {
            Identity = identityResult.Value,
            AlertsError = alertsError,
            Header = header,
            Search = normalizedSearch,
            ZoneId = effectiveZoneId,
            Severity = normalizedSeverity,
            Status = normalizedStatus,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = currentPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount,
            ResetUrl = resetUrl,
            AlertsTable = alertsTable,
            ZoneOptions = zoneOptions,
            SeverityOptions = severityOptions,
            StatusOptions = statusOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
        });
    }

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

    private async Task<IActionResult> BuildMetersViewAsync(
        int userId,
        string? search,
        int? zoneId,
        string? status,
        string? sortBy,
        string? sortDir,
        int page,
        int pageSize,
        int? detailMeterId,
        MeterPreviewFormInput? formInput,
        IReadOnlyDictionary<string, string>? formErrors,
        bool openEditModal,
        string? previewNotice,
        CancellationToken cancellationToken)
    {
        var identityResult = await LoadIdentityAsync(userId, "meters", cancellationToken);
        var header = new PageHeaderViewModel(
            "Meter Management",
            "Monitor smart meters across all distribution zones and review zone-level electricity consumption.",
            "Enterprise Administration");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View("Meters", new EnterpriseMetersViewModel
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
        var effectiveZoneId = zoneId is > 0 ? zoneId : null;

        var zonesTask = apiClient.GetZonesAsync(cancellationToken);
        var metersTask = apiClient.GetMetersPagedAsync(
            new MeterPagedApiQuery
            {
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                Search = normalizedSearch,
                ZoneId = effectiveZoneId,
                Status = normalizedStatus,
                SortBy = sortBy,
                SortDir = sortDir,
            },
            cancellationToken);
        var reportTask = apiClient.GetZoneComparisonReportAsync("Month", cancellationToken: cancellationToken);
        var detailTask = detailMeterId is > 0
            ? apiClient.GetMeterDetailsAsync(detailMeterId.Value, cancellationToken: cancellationToken)
            : null;

        if (detailTask is not null)
        {
            await Task.WhenAll(zonesTask, metersTask, reportTask, detailTask);
        }
        else
        {
            await Task.WhenAll(zonesTask, metersTask, reportTask);
        }

        var zonesResult = zonesTask.Result;
        var metersResult = metersTask.Result;
        var reportResult = reportTask.Result;
        var detailResult = detailTask?.Result;

        var zoneOptions = new List<SelectOptionViewModel>
        {
            new("", "All zones", !effectiveZoneId.HasValue),
        };
        if (zonesResult.IsSuccess && zonesResult.Value is not null)
        {
            foreach (var z in zonesResult.Value.OrderBy(z => z.ZoneName))
            {
                zoneOptions.Add(new SelectOptionViewModel(
                    z.ZoneId.ToString(CultureInfo.InvariantCulture),
                    z.ZoneName,
                    effectiveZoneId == z.ZoneId));
            }
        }

        var statusOptions = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(normalizedStatus)),
            new("Active", "Active", string.Equals(normalizedStatus, "Active", StringComparison.OrdinalIgnoreCase)),
            new("Pending", "Pending", string.Equals(normalizedStatus, "Pending", StringComparison.OrdinalIgnoreCase)),
            new("Deactivated", "Deactivated", string.Equals(normalizedStatus, "Deactivated", StringComparison.OrdinalIgnoreCase)),
        };

        var tariffValues = new[] { "Domestic", "Commercial", "Industrial", "Agricultural" };
        var selectedTariff = formInput?.TariffCategory;
        var tariffOptions = new List<SelectOptionViewModel>
        {
            new("", "Select tariff category", string.IsNullOrWhiteSpace(selectedTariff)),
        };
        foreach (var tariff in tariffValues)
        {
            tariffOptions.Add(new SelectOptionViewModel(
                tariff,
                tariff,
                string.Equals(selectedTariff, tariff, StringComparison.OrdinalIgnoreCase)));
        }

        ChartCardViewModel? consumptionChart = null;
        var report = reportResult.IsSuccess ? reportResult.Value : null;
        var hasConsumptionData = report is not null && report.HasData && report.Zones.Any(z => z.HasData);
        if (hasConsumptionData && report is not null)
        {
            var labels = report.Zones.Select(z => z.ZoneName).ToArray();
            var values = report.Zones.Select(z => z.HasData ? z.CurrentTotalKwh : 0m).ToArray();
            consumptionChart = new ChartCardViewModel(
                CanvasId: "enterprise-meters-zone-consumption-chart",
                Title: "Consumption by Zone",
                Subtitle: $"{report.From:dd MMM} – {report.To:dd MMM yyyy} · Organization total: {report.TotalCurrentKwh.ToString("N2", CultureInfo.InvariantCulture)} {report.Unit}",
                AccessibleDescription: $"Bar chart of total electricity consumption across {report.Zones.Count} zones in {report.Unit}.",
                Chart: new ChartConfigViewModel(
                    Type: "bar",
                    Labels: labels,
                    Datasets:
                    [
                        new ChartDatasetViewModel($"Total consumption ({report.Unit})", values, ColorIndex: 0)
                    ],
                    Unit: report.Unit,
                    ShowLegend: false));
        }

        var resetUrl = Url.Action(nameof(Meters), new { userId = safeUserId }) ?? "/Enterprise/Meters";
        string? metersError = metersResult.IsSuccess && metersResult.Value is not null
            ? null
            : metersResult.ErrorMessage ?? "Unable to load meters.";

        var currentPage = metersResult.Value?.Page ?? normalizedPage;
        var totalCount = metersResult.Value?.TotalCount ?? 0;

        string MeterSortUrl(string col) => Url.Action(nameof(Meters), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            zoneId = effectiveZoneId,
            status = normalizedStatus,
            sortBy = col,
            sortDir = NextSortDir(sortBy, sortDir, col),
            page = 1,
            pageSize = normalizedPageSize,
        }) ?? "#";

        string MeterPageUrl(int targetPage) => Url.Action(nameof(Meters), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            zoneId = effectiveZoneId,
            status = normalizedStatus,
            sortBy,
            sortDir,
            page = targetPage,
            pageSize = normalizedPageSize,
        }) ?? "#";

        var metersTable = new DataTableViewModel
        {
            Caption = "Enterprise meters",
            Columns =
            [
                new("meterNumber", "Meter Number", Sortable: true, SortUrl: MeterSortUrl("meterNumber"), SortDirection: ActiveSortDir(sortBy, sortDir, "meterNumber")),
                new("ownerName", "Owner", Sortable: true, SortUrl: MeterSortUrl("ownerName"), SortDirection: ActiveSortDir(sortBy, sortDir, "ownerName")),
                new("zoneName", "Zone", Sortable: true, SortUrl: MeterSortUrl("zoneName"), SortDirection: ActiveSortDir(sortBy, sortDir, "zoneName")),
                new("status", "Status", Sortable: true, SortUrl: MeterSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
                new("lastReading", "Last Reading", Sortable: true, SortUrl: MeterSortUrl("lastReading"), SortDirection: ActiveSortDir(sortBy, sortDir, "lastReading")),
            ],
            Rows = (metersResult.Value?.Items ?? []).Select(m =>
            {
                var isActive = string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase);
                var toggleLabel = isActive ? "Deactivate" : "Activate";
                var detailUrl = Url.Action(nameof(Meters), new
                {
                    userId = safeUserId,
                    search = normalizedSearch,
                    zoneId = effectiveZoneId,
                    status = normalizedStatus,
                    sortBy,
                    sortDir,
                    page = currentPage,
                    pageSize = normalizedPageSize,
                    detailMeterId = m.MeterId,
                }) ?? "#";

                return new DataTableRowViewModel(
                    m.MeterId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["meterNumber"] = new(m.MeterNumber),
                        ["ownerName"] = new(m.OwnerName),
                        ["zoneName"] = new(m.ZoneName),
                        ["status"] = new(m.Status, m.Status),
                        ["lastReading"] = new(m.LastReading.HasValue ? $"{m.LastReading.Value.ToString("N2", CultureInfo.InvariantCulture)} kWh" : "—"),
                    },
                    [
                        new("View Details", detailUrl, Icon: "eye"),
                        new("Edit", "#", DialogTarget: "meter-edit-modal", Icon: "pencil", DataAttributes: new Dictionary<string, string>
                        {
                            ["meter-edit-id"] = m.MeterId.ToString(CultureInfo.InvariantCulture),
                            ["meter-number"] = m.MeterNumber,
                            ["meter-address"] = m.Address ?? "",
                            ["meter-tariff"] = m.TariffCategory ?? "",
                        }),
                        new(toggleLabel, "#", Variant: isActive ? "destructive" : null, DialogTarget: "meter-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                        {
                            ["meter-toggle-number"] = m.MeterNumber,
                            ["meter-toggle-action"] = toggleLabel,
                        }),
                    ]);
            }).ToArray(),
            EmptyTitle = "No meters match the current filters",
            EmptyDescription = "Try clearing the search term, zone, or status filter.",
            Pagination = metersResult.Value is not null ? BuildPagination(metersResult.Value, MeterPageUrl) : null,
        };

        var closeDetailUrl = Url.Action(nameof(Meters), new
        {
            userId = safeUserId,
            search = normalizedSearch,
            zoneId = effectiveZoneId,
            status = normalizedStatus,
            sortBy,
            sortDir,
            page = currentPage,
            pageSize = normalizedPageSize,
        }) ?? "#";

        return View("Meters", new EnterpriseMetersViewModel
        {
            Identity = identityResult.Value,
            MetersError = metersError,
            ChartError = reportResult.IsSuccess ? null : (reportResult.ErrorMessage ?? "Unable to load consumption chart."),
            Header = header,
            Search = normalizedSearch,
            ZoneId = effectiveZoneId,
            Status = normalizedStatus,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = currentPage,
            PageSize = normalizedPageSize,
            TotalCount = totalCount,
            ResetUrl = resetUrl,
            MetersTable = metersTable,
            ZoneOptions = zoneOptions,
            StatusOptions = statusOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            TariffOptions = tariffOptions,
            ConsumptionChart = consumptionChart,
            HasConsumptionData = hasConsumptionData,
            SelectedMeterDetail = detailResult is { IsSuccess: true } ? detailResult.Value : null,
            MeterDetailError = detailResult is { IsSuccess: false } ? detailResult.ErrorMessage : null,
            CloseDetailUrl = closeDetailUrl,
            FormInput = formInput ?? new MeterPreviewFormInput(),
            FormErrors = formErrors ?? new Dictionary<string, string>(),
            OpenEditModal = openEditModal,
            PreviewNotice = previewNotice,
        });
    }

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
