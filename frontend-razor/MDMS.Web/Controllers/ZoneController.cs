using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Policy = MdmsPolicies.ZoneAdminOnly)]
public sealed class ZoneController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor) : Controller
{
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();
    private const string AsyncTablePartialHeader = "X-MDMS-Table-Partial";
    private static readonly string[] DashboardRanges = ["Week", "Month"];
    private static readonly string[] MeterDetailRanges = ["Day", "Week", "Month", "Year"];
    private static readonly string[] AllowedStatuses = ["Active", "Pending", "Deactivated"];
    private static readonly string[] AllowedTariffs = ["Residential", "Commercial", "Industrial"];
    private static readonly int[] AllowedPageSizes = [10, 25, 50];

    private bool IsAsyncTablePartialRequest()
        => string.Equals(Request.Headers[AsyncTablePartialHeader], "1", StringComparison.Ordinal);

    private IActionResult AsyncTablePartial(AsyncTableRegionViewModel model, int statusCode = StatusCodes.Status200OK)
    {
        Response.Headers.Append("Vary", AsyncTablePartialHeader);
        Response.Headers.CacheControl = "no-store";
        Response.StatusCode = statusCode;
        return PartialView("Components/_AsyncTableRegion", model);
    }

    [HttpGet]
    public IActionResult Index()
        => RedirectToAction(nameof(Dashboard));

    [HttpGet]
    public async Task<IActionResult> Dashboard(
        string? range = "Week",
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId: null, "dashboard", cancellationToken);
        var selectedRange = NormalizeRange(range, DashboardRanges, "Week");
        var header = new PageHeaderViewModel(
            "Zone Dashboard",
            "Monitor active smart meters, zone consumption trends, and pending operational alerts.",
            "Zone Administration");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new ZoneDashboardViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
                SelectedRange = selectedRange,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            return View(new ZoneDashboardViewModel
            {
                Identity = identity,
                DashboardError = "The selected Zone Admin identity is not assigned to a development zone.",
                Header = header,
                SelectedRange = selectedRange,
            });
        }

        var dashboardResult = await apiClient.GetZoneDashboardAsync(zoneId, cancellationToken);
        if (!dashboardResult.IsSuccess || dashboardResult.Value is null)
        {
            return View(new ZoneDashboardViewModel
            {
                Identity = identity,
                DashboardError = dashboardResult.ErrorMessage ?? "The backend returned no zone dashboard data.",
                Header = header,
                SelectedRange = selectedRange,
            });
        }

        var d = dashboardResult.Value;
        var zoneHeader = new PageHeaderViewModel(
            "Zone Dashboard",
            "Monitor active smart meters, zone consumption trends, and pending operational alerts.",
            string.IsNullOrWhiteSpace(d.Location) ? $"{d.ZoneName} Zone" : $"{d.ZoneName} Zone · {d.Location}");

        var metersUrl = Url.Action(nameof(Meters), new { userId = identity.UserId }) ?? "#";
        var alertsUrl = Url.Action(nameof(Alerts), new { userId = identity.UserId }) ?? "#";
        var addMeterUrl = Url.Action(nameof(Meters), new { userId = identity.UserId, openAdd = true }) ?? metersUrl;
        var generateReportUrl = Url.Action(nameof(Reports), new { userId = identity.UserId }) ?? "#";

        var usageValue = d.HasConsumptionData
            ? $"{d.CurrentAvgPerMeterKwh.ToString("N1", CultureInfo.InvariantCulture)} {d.Unit}/meter"
            : "—";
        var usageHint = BuildUsageHint(d);

        var kpiCards = new List<StatCardViewModel>
        {
            new(
                "Active Meters",
                d.ActiveMeters.ToString("N0", CultureInfo.InvariantCulture),
                $"{d.TotalMeters} total in zone · {d.DeactivatedMeters} deactivated",
                metersUrl),
            new(
                "Average Usage",
                usageValue,
                usageHint),
            new(
                "Pending Alerts",
                d.PendingAlerts.ToString("N0", CultureInfo.InvariantCulture),
                $"{d.OpenAlerts} open · {d.AcknowledgedAlerts} acknowledged",
                alertsUrl),
        };

        var weeklySeries = d.WeeklyConsumptionSeries ?? [];
        var monthlySeries = d.MonthlyConsumptionSeries ?? [];
        var hasWeeklyData = weeklySeries.Any(p => p.HasData);
        var hasMonthlyData = monthlySeries.Any(p => p.HasData);

        var weeklyChart = BuildDashboardChartCard(
            "Zone Consumption",
            "Daily zone consumption vs previous week.",
            "zone-dashboard-consumption-chart",
            weeklySeries,
            d.Unit,
            "Week");

        var monthlyChart = BuildDashboardChartCard(
            "Zone Consumption",
            "Weekly zone consumption vs previous month.",
            "zone-dashboard-consumption-chart",
            monthlySeries,
            d.Unit,
            "Month");

        var latestDateNote = d.LatestReadingDate.HasValue
            ? $" through {d.LatestReadingDate.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}"
            : "";

        return View(new ZoneDashboardViewModel
        {
            Identity = identity,
            Header = zoneHeader,
            KpiCards = kpiCards,
            SelectedRange = selectedRange,
            WeeklyChart = weeklyChart,
            MonthlyChart = monthlyChart,
            HasWeeklyData = hasWeeklyData,
            HasMonthlyData = hasMonthlyData,
            WeeklyFooter = $"Zone-scoped weekly consumption series for {d.ZoneName} zone{latestDateNote}.",
            MonthlyFooter = $"Zone-scoped monthly consumption series for {d.ZoneName} zone{latestDateNote}.",
            AddMeterUrl = addMeterUrl,
            GenerateReportUrl = generateReportUrl,
        });
    }

    [HttpGet]
    public async Task<IActionResult> Meters(
        int userId = 0,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        bool openAdd = false,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "meters", cancellationToken);

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel(
                            "Identity could not be loaded",
                            identityResult.ErrorMessage ?? "The backend returned no identity.",
                            "Choose identity",
                            Url.Action("Index", "Home"))),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneMetersViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = new PageHeaderViewModel("Meter Management"),
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            var zoneErr = "The selected Zone Admin identity is not assigned to a development zone.";
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel("Zone context unavailable", zoneErr)),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneMetersViewModel
            {
                Identity = identity,
                ZoneScopeError = zoneErr,
                Header = new PageHeaderViewModel("Meter Management"),
            });
        }

        var model = await BuildMetersViewModelAsync(
            identity,
            zoneId,
            search,
            status,
            sortBy,
            sortDir,
            page,
            pageSize,
            isPartial,
            openFormModal: openAdd,
            formMode: "add",
            formInput: new ZoneMeterPreviewFormInput { InstalledDate = DateOnly.FromDateTime(DateTime.Today) },
            formErrors: new Dictionary<string, string>(),
            previewNotice: null,
            cancellationToken);

        if (isPartial)
        {
            var hasFilters = !string.IsNullOrWhiteSpace(model.Search) || !string.IsNullOrWhiteSpace(model.Status);
            var showReset = hasFilters || model.PageSize != 10 || !string.IsNullOrWhiteSpace(model.SortBy);
            ErrorStateViewModel? regionError = model.MetersError is not null
                ? new ErrorStateViewModel(
                    "Meters could not be loaded",
                    model.MetersError,
                    "Retry",
                    Url.Action(nameof(Meters), new
                    {
                        userId = identity.UserId,
                        search = model.Search,
                        status = model.Status,
                        sortBy = model.SortBy,
                        sortDir = model.SortDir,
                        page = model.Page,
                        pageSize = model.PageSize,
                    }))
                : null;

            return AsyncTablePartial(new AsyncTableRegionViewModel(
                regionError is null ? model.MetersTable : null,
                regionError,
                regionError is null ? $"{model.TotalCount} meters" : null,
                showReset,
                model.ResetUrl));
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateMeterPreview(
        int userId,
        [Bind(Prefix = "FormInput")] ZoneMeterPreviewFormInput formInput,
        string formMode = "add",
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "meters", cancellationToken);
        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View("Meters", new ZoneMetersViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = new PageHeaderViewModel("Meter Management"),
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            return View("Meters", new ZoneMetersViewModel
            {
                Identity = identity,
                ZoneScopeError = "The selected Zone Admin identity is not assigned to a development zone.",
                Header = new PageHeaderViewModel("Meter Management"),
            });
        }

        var normalizedMode = string.Equals(formMode, "edit", StringComparison.OrdinalIgnoreCase) ? "edit" : "add";
        var zoneUsersResult = await apiClient.GetUsersByZoneAsync(zoneId, cancellationToken);
        var zoneConsumers = (zoneUsersResult.Value ?? [])
            .Where(u => string.Equals(u.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (formInput.OwnerUserId.HasValue && !zoneConsumers.Any(c => c.UserId == formInput.OwnerUserId.Value))
        {
            ModelState.AddModelError("FormInput.OwnerUserId", "Selected owner must be a customer in your assigned zone.");
        }

        if (!ModelState.IsValid)
        {
            var errors = ExtractFormErrors("FormInput.");
            var invalidModel = await BuildMetersViewModelAsync(
                identity,
                zoneId,
                search,
                status,
                sortBy,
                sortDir,
                page,
                pageSize,
                skipOwnersLookup: false,
                openFormModal: true,
                formMode: normalizedMode,
                formInput: formInput,
                formErrors: errors,
                previewNotice: null,
                cancellationToken);

            return View("Meters", invalidModel);
        }

        var actionLabel = normalizedMode == "edit" ? "Edit Meter" : "Add Meter";
        var ownerName = zoneConsumers.FirstOrDefault(c => c.UserId == formInput.OwnerUserId)?.FullName ?? $"Customer #{formInput.OwnerUserId}";
        var notice = $"{actionLabel} validation passed for \"{formInput.MeterNumber.Trim()}\" ({ownerName}, {formInput.TariffCategory}). Phase 1 preview only — no changes were saved to the database.";

        var validModel = await BuildMetersViewModelAsync(
            identity,
            zoneId,
            search,
            status,
            sortBy,
            sortDir,
            page,
            pageSize,
            skipOwnersLookup: false,
            openFormModal: false,
            formMode: "add",
            formInput: new ZoneMeterPreviewFormInput { InstalledDate = DateOnly.FromDateTime(DateTime.Today) },
            formErrors: new Dictionary<string, string>(),
            previewNotice: notice,
            cancellationToken);

        return View("Meters", validModel);
    }

    [HttpGet]
    public async Task<IActionResult> MeterDetails(
        int id,
        int userId = 0,
        string? range = "Week",
        int page = 1,
        int pageSize = 10,
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var isChartPartial = string.Equals(Request.Headers["X-MDMS-Chart-Partial"], "1", StringComparison.Ordinal);
        var identityResult = await LoadIdentityAsync(userId, "meters", cancellationToken);
        var backUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.Action(nameof(Meters), new { userId }) ?? "/Zone/Meters";
        var selectedRange = NormalizeRange(range, MeterDetailRanges, "Week");
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 10;

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            if (isChartPartial)
            {
                return Json(new { hasData = false, error = identityResult.ErrorMessage ?? "The backend returned no identity." });
            }
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel("Identity could not be loaded", identityResult.ErrorMessage ?? "The backend returned no identity.")),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneMeterDetailsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                BackToMetersUrl = backUrl,
                SelectedRange = selectedRange,
                ReturnUrl = backUrl,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            var zoneErr = "The selected Zone Admin identity is not assigned to a development zone.";
            if (isChartPartial)
            {
                return Json(new { hasData = false, error = zoneErr });
            }
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(null, new ErrorStateViewModel("Zone context unavailable", zoneErr)),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneMeterDetailsViewModel
            {
                Identity = identity,
                ZoneScopeError = zoneErr,
                BackToMetersUrl = backUrl,
                SelectedRange = selectedRange,
                ReturnUrl = backUrl,
            });
        }

        if (isChartPartial)
        {
            Response.Headers.Append("Vary", "X-MDMS-Chart-Partial");
            Response.Headers.CacheControl = "no-store";
            var chartOnlyResult = await apiClient.GetConsumptionAnalyticsAsync("meter", scopeId: id, meterId: id, timeRange: selectedRange, cancellationToken: cancellationToken);
            if (!chartOnlyResult.IsSuccess || chartOnlyResult.Value is null)
            {
                return Json(new
                {
                    hasData = false,
                    subtitle = $"{selectedRange} consumption trend.",
                    error = chartOnlyResult.ErrorMessage ?? "Usage chart data could not be loaded.",
                });
            }

            var chartOnlyPoints = chartOnlyResult.Value.Points ?? [];
            var chartOnlyHasData = chartOnlyResult.Value.HasData && chartOnlyPoints.Any(p => p.HasData);
            var chartOnlyConfig = chartOnlyHasData ? BuildMeterUsageChartConfig(chartOnlyResult.Value, chartOnlyPoints) : null;
            return Json(new
            {
                hasData = chartOnlyHasData,
                subtitle = $"{selectedRange} consumption trend in {chartOnlyResult.Value.Unit}.",
                error = (string?)null,
                chart = chartOnlyConfig,
            });
        }

        if (isPartial)
        {
            var partialReadingsResult = await apiClient.GetMeterReadingsPagedAsync(
                new MeterReadingPagedApiQuery
                {
                    MeterId = id,
                    ZoneId = zoneId,
                    Page = normalizedPage,
                    PageSize = normalizedPageSize,
                    SortBy = "readingTime",
                    SortDir = "desc",
                },
                cancellationToken);

            if (!partialReadingsResult.IsSuccess || partialReadingsResult.Value is null)
            {
                return AsyncTablePartial(new AsyncTableRegionViewModel(
                    null,
                    new ErrorStateViewModel(
                        "Readings could not be loaded",
                        partialReadingsResult.ErrorMessage ?? "The backend returned no reading data.",
                        "Retry",
                        Url.Action(nameof(MeterDetails), new { id, userId = identity.UserId, range = selectedRange, page = normalizedPage, pageSize = normalizedPageSize, returnUrl = backUrl }))));
            }

            var partialTable = BuildReadingsTable(partialReadingsResult.Value, id, identity.UserId, selectedRange, backUrl);
            return AsyncTablePartial(new AsyncTableRegionViewModel(
                partialTable,
                null,
                $"{partialReadingsResult.Value.TotalCount} readings",
                normalizedPageSize != 10,
                Url.Action(nameof(MeterDetails), new { id, userId = identity.UserId, range = selectedRange, returnUrl = backUrl }) ?? "#"));
        }

        var meterTask = apiClient.GetMeterDetailsAsync(id, zoneId: zoneId, cancellationToken: cancellationToken);
        var chartTask = apiClient.GetConsumptionAnalyticsAsync("meter", scopeId: id, meterId: id, timeRange: selectedRange, cancellationToken: cancellationToken);
        var readingsTask = apiClient.GetMeterReadingsPagedAsync(
            new MeterReadingPagedApiQuery
            {
                MeterId = id,
                ZoneId = zoneId,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                SortBy = "readingTime",
                SortDir = "desc",
            },
            cancellationToken);

        await Task.WhenAll(meterTask, chartTask, readingsTask);

        var meterResult = meterTask.Result;
        if (!meterResult.IsSuccess || meterResult.Value is null)
        {
            var isNotFound = meterResult.ErrorMessage?.Contains("not found", StringComparison.OrdinalIgnoreCase) == true;
            return View(new ZoneMeterDetailsViewModel
            {
                Identity = identity,
                IsNotFound = isNotFound,
                MeterError = isNotFound
                    ? "The requested meter was not found or does not belong to your assigned zone."
                    : (meterResult.ErrorMessage ?? "The backend returned no meter details."),
                Header = new PageHeaderViewModel("Meter Details", null, "Zone Admin · Meter Management", "Back to Meters", backUrl),
                BackToMetersUrl = backUrl,
                SelectedRange = selectedRange,
                ReturnUrl = backUrl,
            });
        }

        var meter = meterResult.Value;
        if (meter.ZoneId != zoneId)
        {
            return View(new ZoneMeterDetailsViewModel
            {
                Identity = identity,
                IsNotFound = true,
                MeterError = "This meter belongs to a different zone and cannot be viewed in the current zone context.",
                Header = new PageHeaderViewModel("Meter Details", null, "Zone Admin · Meter Management", "Back to Meters", backUrl),
                BackToMetersUrl = backUrl,
                SelectedRange = selectedRange,
                ReturnUrl = backUrl,
            });
        }

        var chartResult = chartTask.Result;
        ChartCardViewModel? usageChart = null;
        string? chartError = null;
        var hasChartData = false;

        if (!chartResult.IsSuccess || chartResult.Value is null)
        {
            chartError = chartResult.ErrorMessage ?? "Usage chart data could not be loaded.";
        }
        else
        {
            var points = chartResult.Value.Points ?? [];
            hasChartData = chartResult.Value.HasData && points.Any(p => p.HasData);
            if (hasChartData)
            {
                usageChart = new ChartCardViewModel(
                    $"meter-usage-chart-{meter.MeterId}",
                    "Meter Usage",
                    $"{selectedRange} consumption trend in {chartResult.Value.Unit}.",
                    $"Line chart showing {selectedRange.ToLowerInvariant()} consumption for meter {meter.MeterNumber}",
                    new TimeRangeToggleViewModel("meter-usage-range", selectedRange, MeterDetailRanges),
                    BuildMeterUsageChartConfig(chartResult.Value, points));
            }
        }

        var readingsResult = readingsTask.Result;
        var readingsTable = new DataTableViewModel();
        string? readingsError = null;
        var readingsTotal = 0;

        if (!readingsResult.IsSuccess || readingsResult.Value is null)
        {
            readingsError = readingsResult.ErrorMessage ?? "Recent readings could not be loaded.";
        }
        else
        {
            readingsTotal = readingsResult.Value.TotalCount;
            readingsTable = BuildReadingsTable(readingsResult.Value, meter.MeterId, identity.UserId, selectedRange, backUrl);
        }

        return View(new ZoneMeterDetailsViewModel
        {
            Identity = identity,
            Header = new PageHeaderViewModel(
                $"Meter {meter.MeterNumber}",
                $"{meter.ZoneName} Zone · Owned by {meter.OwnerName}",
                "Meter Details",
                "Back",
                backUrl),
            BackToMetersUrl = backUrl,
            Meter = meter,
            SelectedRange = selectedRange,
            UsageChart = usageChart,
            ChartError = chartError,
            HasChartData = hasChartData,
            ReadingsError = readingsError,
            ReadingsTable = readingsTable,
            ReadingsTotalCount = readingsTotal,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            ReturnUrl = backUrl,
        });
    }

    [HttpGet]
    public async Task<IActionResult> Users(
        int userId = 0,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "users", cancellationToken);

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel(
                            "Identity could not be loaded",
                            identityResult.ErrorMessage ?? "The backend returned no identity.",
                            "Choose identity",
                            Url.Action("Index", "Home"))),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneUsersViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = new PageHeaderViewModel("User Management"),
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            var zoneErr = "The selected Zone Admin identity is not assigned to a development zone.";
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(null, new ErrorStateViewModel("Zone context unavailable", zoneErr)),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneUsersViewModel
            {
                Identity = identity,
                ZoneScopeError = zoneErr,
                Header = new PageHeaderViewModel("User Management"),
            });
        }

        var model = await BuildUsersViewModelAsync(
            identity,
            zoneId,
            search,
            sortBy,
            sortDir,
            page,
            pageSize,
            openFormModal: false,
            formMode: "add",
            formInput: new ZoneCustomerPreviewFormInput(),
            formErrors: new Dictionary<string, string>(),
            previewNotice: null,
            cancellationToken);

        if (isPartial)
        {
            var showReset = !string.IsNullOrWhiteSpace(model.Search) || model.PageSize != 10 || !string.IsNullOrWhiteSpace(model.SortBy);
            ErrorStateViewModel? regionError = model.UsersError is not null
                ? new ErrorStateViewModel(
                    "Customers could not be loaded",
                    model.UsersError,
                    "Retry",
                    Url.Action(nameof(Users), new
                    {
                        userId = identity.UserId,
                        search = model.Search,
                        sortBy = model.SortBy,
                        sortDir = model.SortDir,
                        page = model.Page,
                        pageSize = model.PageSize,
                    }))
                : null;

            return AsyncTablePartial(new AsyncTableRegionViewModel(
                regionError is null ? model.UsersTable : null,
                regionError,
                regionError is null ? $"{model.TotalCount} customers" : null,
                showReset,
                model.ResetUrl));
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateCustomerPreview(
        int userId,
        [Bind(Prefix = "FormInput")] ZoneCustomerPreviewFormInput formInput,
        string formMode = "add",
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "users", cancellationToken);
        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View("Users", new ZoneUsersViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = new PageHeaderViewModel("User Management"),
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            return View("Users", new ZoneUsersViewModel
            {
                Identity = identity,
                ZoneScopeError = "The selected Zone Admin identity is not assigned to a development zone.",
                Header = new PageHeaderViewModel("User Management"),
            });
        }

        var normalizedMode = string.Equals(formMode, "edit", StringComparison.OrdinalIgnoreCase) ? "edit" : "add";
        if (!ModelState.IsValid)
        {
            var errors = ExtractFormErrors("FormInput.");
            var invalidModel = await BuildUsersViewModelAsync(
                identity,
                zoneId,
                search,
                sortBy,
                sortDir,
                page,
                pageSize,
                openFormModal: true,
                formMode: normalizedMode,
                formInput: formInput,
                formErrors: errors,
                previewNotice: null,
                cancellationToken);

            return View("Users", invalidModel);
        }

        var actionLabel = normalizedMode == "edit" ? "Edit Customer" : "Add Customer";
        var notice = $"{actionLabel} validation passed for \"{formInput.FullName.Trim()}\" ({formInput.Email.Trim()}). Phase 1 preview only — no changes were saved to the database.";

        var validModel = await BuildUsersViewModelAsync(
            identity,
            zoneId,
            search,
            sortBy,
            sortDir,
            page,
            pageSize,
            openFormModal: false,
            formMode: "add",
            formInput: new ZoneCustomerPreviewFormInput(),
            formErrors: new Dictionary<string, string>(),
            previewNotice: notice,
            cancellationToken);

        return View("Users", validModel);
    }

    [HttpGet]
    public async Task<IActionResult> UserDetails(
        int id,
        int userId = 0,
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "users", cancellationToken);
        var backUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.Action(nameof(Users), new { userId }) ?? "/Zone/Users";

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new ZoneUserDetailsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                BackToUsersUrl = backUrl,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            return View(new ZoneUserDetailsViewModel
            {
                Identity = identity,
                ZoneScopeError = "The selected Zone Admin identity is not assigned to a development zone.",
                BackToUsersUrl = backUrl,
            });
        }

        var customerResult = await apiClient.GetUserDetailsAsync(id, cancellationToken);
        if (!customerResult.IsSuccess || customerResult.Value is null)
        {
            var isNotFound = customerResult.ErrorMessage?.Contains("not found", StringComparison.OrdinalIgnoreCase) == true;
            return View(new ZoneUserDetailsViewModel
            {
                Identity = identity,
                IsNotFound = isNotFound,
                CustomerError = isNotFound
                    ? "The requested customer could not be found."
                    : (customerResult.ErrorMessage ?? "Customer details could not be loaded."),
                Header = new PageHeaderViewModel("Customer Details", null, "Zone Admin · User Management", "Back to Customers", backUrl),
                BackToUsersUrl = backUrl,
            });
        }

        var customer = customerResult.Value;
        if (customer.ZoneId != zoneId || !string.Equals(customer.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(new ZoneUserDetailsViewModel
            {
                Identity = identity,
                IsNotFound = true,
                CustomerError = "This user does not belong to your assigned zone's customer directory.",
                Header = new PageHeaderViewModel("Customer Details", null, "Zone Admin · User Management", "Back to Customers", backUrl),
                BackToUsersUrl = backUrl,
            });
        }

        var currentDetailUrl = Url.Action(nameof(UserDetails), new { id = customer.UserId, userId = identity.UserId, returnUrl = backUrl }) ?? backUrl;
        var zoneMeters = (customer.Meters ?? []).Where(m => m.ZoneId == zoneId).ToArray();

        var summaryCards = new List<StatCardViewModel>
        {
            new("Total Meters", zoneMeters.Length.ToString("N0", CultureInfo.InvariantCulture), "Assigned in current zone"),
            new("Active Meters", zoneMeters.Count(m => string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToString("N0", CultureInfo.InvariantCulture), "Currently reporting"),
            new("Account Status", customer.Status, customer.ZoneName is not null ? $"{customer.ZoneName} Zone" : null),
        };

        var rows = zoneMeters.Select(m =>
        {
            var meterDetailsUrl = Url.Action(nameof(MeterDetails), new
            {
                id = m.MeterId,
                userId = identity.UserId,
                returnUrl = currentDetailUrl,
            }) ?? "#";

            return new DataTableRowViewModel(
                m.MeterId.ToString(CultureInfo.InvariantCulture),
                new Dictionary<string, DataTableCellViewModel>
                {
                    ["meterNumber"] = new(m.MeterNumber),
                    ["tariff"] = new(string.IsNullOrWhiteSpace(m.TariffCategory) ? "—" : m.TariffCategory),
                    ["status"] = new(m.Status, m.Status),
                    ["lastReading"] = new(m.LastReading.HasValue ? $"{m.LastReading.Value.ToString("N2", CultureInfo.InvariantCulture)} kWh" : "—"),
                },
                [
                    new("View Meter", meterDetailsUrl, Icon: "eye"),
                ]);
        }).ToArray();

        var metersTable = new DataTableViewModel
        {
            Caption = $"Meters owned by {customer.FullName}",
            Columns =
            [
                new("meterNumber", "Meter ID"),
                new("tariff", "Tariff"),
                new("status", "Status"),
                new("lastReading", "Last Reading"),
            ],
            Rows = rows,
            EmptyTitle = "No meters assigned",
            EmptyDescription = "This customer currently has no meters registered in your zone.",
        };

        return View(new ZoneUserDetailsViewModel
        {
            Identity = identity,
            Header = new PageHeaderViewModel(
                customer.FullName,
                $"Customer #{customer.UserId} · {customer.ZoneName ?? $"Zone {zoneId}"}",
                "Customer Details",
                "Back to Customers",
                backUrl),
            BackToUsersUrl = backUrl,
            Customer = customer,
            SummaryCards = summaryCards,
            MetersTable = metersTable,
        });
    }

    [HttpGet]
    public async Task<IActionResult> Reports(
        int userId = 0,
        DateOnly? from = null,
        DateOnly? to = null,
        int? meterId = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "reports", cancellationToken);
        var header = new PageHeaderViewModel(
            "Reports & Analytics",
            "Analyze zone energy consumption trends, filter by date range or meter, and preview summary reports.",
            "Zone Administration",
            "Generate Report (Preview)",
            ActionDialogTarget: "zone-report-preview-modal");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(null, new ErrorStateViewModel("Identity could not be loaded", identityResult.ErrorMessage ?? "The backend returned no identity.")),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneReportsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            var zoneErr = "The selected Zone Admin identity is not assigned to a development zone.";
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(null, new ErrorStateViewModel("Zone context unavailable", zoneErr)),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneReportsViewModel
            {
                Identity = identity,
                ZoneScopeError = zoneErr,
                Header = header,
            });
        }

        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 10;
        var normalizedSortBy = NormalizeReportSortBy(sortBy);
        var normalizedSortDir = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
        var resetUrl = Url.Action(nameof(Reports), new { userId = identity.UserId }) ?? "/Zone/Reports";

        string? validationError = null;
        if (from.HasValue != to.HasValue)
        {
            validationError = "Please provide both From and To dates to filter by date range.";
        }
        else if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            validationError = "From date cannot be later than To date.";
        }

        var metersTask = isPartial ? null : apiClient.GetMetersByZoneAsync(zoneId, cancellationToken);
        Task<ApiReadResult<ZoneUsageReportApiResponse>>? reportTask = validationError is not null
            ? null
            : apiClient.GetZoneUsageReportAsync(
                zoneId,
                from,
                to,
                meterId,
                normalizedPage,
                normalizedPageSize,
                normalizedSortBy ?? "totalConsumptionKwh",
                normalizedSortDir,
                cancellationToken);

        if (metersTask is not null && reportTask is not null)
        {
            await Task.WhenAll(metersTask, reportTask);
        }
        else if (metersTask is not null)
        {
            await metersTask;
        }
        else if (reportTask is not null)
        {
            await reportTask;
        }

        var zoneMeters = (metersTask?.Result.Value ?? []).OrderBy(m => m.MeterNumber).ToArray();
        var meterOptions = new List<SelectOptionViewModel>
        {
            new("", "All meters in zone", !meterId.HasValue),
        };
        foreach (var m in zoneMeters)
        {
            meterOptions.Add(new SelectOptionViewModel(
                m.MeterId.ToString(CultureInfo.InvariantCulture),
                $"{m.MeterNumber} ({m.Status})",
                meterId == m.MeterId));
        }

        var selectedMeterLabel = meterId.HasValue
            ? (zoneMeters.FirstOrDefault(m => m.MeterId == meterId.Value)?.MeterNumber ?? $"Meter #{meterId.Value}")
            : "All meters in zone";

        if (validationError is not null)
        {
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(null, new ErrorStateViewModel("Invalid report filter", validationError)),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneReportsViewModel
            {
                Identity = identity,
                Header = header,
                ValidationError = validationError,
                From = from,
                To = to,
                MeterId = meterId,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                HasActiveFilters = from.HasValue || to.HasValue || meterId.HasValue,
                ResetUrl = resetUrl,
                MeterOptions = meterOptions,
                PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
                SelectedMeterLabel = selectedMeterLabel,
            });
        }

        var reportResult = reportTask!.Result;
        if (!reportResult.IsSuccess || reportResult.Value is null)
        {
            var errMsg = reportResult.ErrorMessage ?? "The backend returned no zone usage report.";
            if (isPartial)
            {
                return AsyncTablePartial(new AsyncTableRegionViewModel(
                    null,
                    new ErrorStateViewModel("Report summary unavailable", errMsg, "Retry", Url.Action(nameof(Reports), new { userId = identity.UserId, from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, sortBy = normalizedSortBy, sortDir = normalizedSortDir, page = normalizedPage, pageSize = normalizedPageSize }))));
            }

            return View(new ZoneReportsViewModel
            {
                Identity = identity,
                Header = header,
                ReportError = errMsg,
                From = from,
                To = to,
                MeterId = meterId,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                HasActiveFilters = from.HasValue || to.HasValue || meterId.HasValue,
                ResetUrl = resetUrl,
                MeterOptions = meterOptions,
                PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
                SelectedMeterLabel = selectedMeterLabel,
            });
        }

        var report = reportResult.Value;
        var activeSort = normalizedSortBy ?? "totalConsumptionKwh";
        var currentReportUrl = Url.Action(nameof(Reports), new
        {
            userId = identity.UserId,
            from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            meterId,
            sortBy = activeSort,
            sortDir = normalizedSortDir,
            page = normalizedPage,
            pageSize = normalizedPageSize,
        }) ?? resetUrl;

        var summaryColumns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("meterNumber", "Meter ID", activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { userId = identity.UserId, from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, sortBy = "meterNumber", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("ownerName", "Owner", activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { userId = identity.UserId, from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, sortBy = "ownerName", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", "Status", activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { userId = identity.UserId, from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, sortBy = "status", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("totalConsumptionKwh", "Total Usage", activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { userId = identity.UserId, from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, sortBy = "totalConsumptionKwh", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("averageDailyKwh", "Avg / Day", activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { userId = identity.UserId, from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, sortBy = "averageDailyKwh", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("readingCount", "Readings", activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { userId = identity.UserId, from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, sortBy = "readingCount", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
        };

        var summaryRows = report.MeterSummaries.Items.Select(r => new DataTableRowViewModel(
            r.MeterId.ToString(CultureInfo.InvariantCulture),
            new Dictionary<string, DataTableCellViewModel>
            {
                ["meterNumber"] = new(r.MeterNumber),
                ["ownerName"] = new(r.OwnerName),
                ["status"] = new(r.Status, r.Status),
                ["totalConsumptionKwh"] = new($"{r.TotalConsumptionKwh.ToString("N2", CultureInfo.InvariantCulture)} {report.Unit}"),
                ["averageDailyKwh"] = new($"{r.AverageDailyKwh.ToString("N2", CultureInfo.InvariantCulture)} {report.Unit}"),
                ["readingCount"] = new(r.ReadingCount.ToString("N0", CultureInfo.InvariantCulture)),
            },
            [
                new("View Meter", Url.Action(nameof(MeterDetails), new { id = r.MeterId, userId = identity.UserId, returnUrl = currentReportUrl }) ?? "#", Icon: "eye"),
            ])).ToArray();

        var summaryTable = new DataTableViewModel
        {
            Caption = "Zone usage report summary",
            Columns = summaryColumns,
            Rows = summaryRows,
            EmptyTitle = "No meter usage records found",
            EmptyDescription = "Try widening the date range or clearing the meter filter.",
            Pagination = BuildPagination(report.MeterSummaries, p => Url.Action(nameof(Reports), new
            {
                userId = identity.UserId,
                from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                meterId,
                sortBy = activeSort,
                sortDir = normalizedSortDir,
                page = p,
                pageSize = normalizedPageSize,
            }) ?? "#"),
        };

        if (isPartial)
        {
            var showReset = from.HasValue || to.HasValue || meterId.HasValue || normalizedPageSize != 10;
            return AsyncTablePartial(new AsyncTableRegionViewModel(
                summaryTable,
                null,
                $"{report.MeterSummaries.TotalCount} meters",
                showReset,
                resetUrl));
        }

        var points = report.TrendSeries ?? [];
        var hasChartData = report.HasData && points.Any(p => p.HasData);
        var periodLabel = $"{report.From.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)} – {report.To.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)}";
        var totalDisplay = $"{report.TotalConsumptionKwh.ToString("N2", CultureInfo.InvariantCulture)} {report.Unit}";
        var avgDailyDisplay = $"{report.AverageDailyConsumptionKwh.ToString("N2", CultureInfo.InvariantCulture)} {report.Unit}/day";

        ChartCardViewModel? trendChart = hasChartData
            ? new ChartCardViewModel(
                "zone-reports-trend-chart",
                "Energy Usage Trend",
                $"{periodLabel} · {selectedMeterLabel}",
                $"Line chart showing zone energy usage trend from {periodLabel}",
                null,
                new ChartConfigViewModel(
                    "line",
                    points.Select(p => p.Label).ToArray(),
                    [
                        new ChartDatasetViewModel(
                            $"Current ({report.Unit})",
                            points.Select(p => p.CurrentKwh).ToArray(),
                            ColorToken: "--chart-1",
                            Fill: true),
                        new ChartDatasetViewModel(
                            $"Previous ({report.Unit})",
                            points.Select(p => p.PreviousKwh).ToArray(),
                            ColorToken: "--chart-4",
                            Fill: false),
                    ],
                    report.Unit))
            : null;

        var summaryCards = new List<StatCardViewModel>
        {
            new("Total Consumption", totalDisplay, periodLabel),
            new("Average Daily Usage", avgDailyDisplay, $"{report.ActiveMeterCount} active of {report.MeterCount} meters"),
            new("Readings Included", report.ReadingCount.ToString("N0", CultureInfo.InvariantCulture), selectedMeterLabel),
        };

        return View(new ZoneReportsViewModel
        {
            Identity = identity,
            Header = header,
            From = from ?? report.From,
            To = to ?? report.To,
            MeterId = meterId,
            SortBy = activeSort,
            SortDir = normalizedSortDir,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            HasActiveFilters = from.HasValue || to.HasValue || meterId.HasValue,
            ResetUrl = resetUrl,
            MeterOptions = meterOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            SummaryCards = summaryCards,
            TrendChart = trendChart,
            HasChartData = hasChartData,
            SummaryTable = summaryTable,
            TotalCount = report.MeterSummaries.TotalCount,
            PeriodSummaryLabel = periodLabel,
            SelectedMeterLabel = selectedMeterLabel,
            TotalConsumptionDisplay = totalDisplay,
            AverageDailyDisplay = avgDailyDisplay,
            ReadingCount = report.ReadingCount,
        });
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(
        int userId = 0,
        string? severity = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "alerts", cancellationToken);
        var header = new PageHeaderViewModel(
            "Alerts",
            "Monitor operational alerts, severity levels, and resolution status in your zone.",
            "Zone Administration");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(null, new ErrorStateViewModel("Identity could not be loaded", identityResult.ErrorMessage ?? "The backend returned no identity.")),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneAlertsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            var zoneErr = "The selected Zone Admin identity is not assigned to a development zone.";
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(null, new ErrorStateViewModel("Zone context unavailable", zoneErr)),
                    StatusCodes.Status400BadRequest);
            }

            return View(new ZoneAlertsViewModel
            {
                Identity = identity,
                ZoneScopeError = zoneErr,
                Header = header,
            });
        }

        var allowedSeverities = new[] { "Critical", "High", "Medium", "Low" };
        var allowedAlertStatuses = new[] { "Open", "Acknowledged", "Resolved" };
        var normalizedSeverity = allowedSeverities.FirstOrDefault(s => string.Equals(s, severity?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedStatus = allowedAlertStatuses.FirstOrDefault(s => string.Equals(s, status?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedSortBy = NormalizeAlertSortBy(sortBy) ?? "createdAt";
        var normalizedSortDir = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 10;
        var resetUrl = Url.Action(nameof(Alerts), new { userId = identity.UserId }) ?? "/Zone/Alerts";

        var alertsResult = await apiClient.GetAlertsPagedAsync(
            new AlertPagedApiQuery
            {
                ZoneId = zoneId,
                Severity = normalizedSeverity,
                Status = normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
            },
            cancellationToken);

        var columns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("title", "Alert", normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { userId = identity.UserId, severity = normalizedSeverity, status = normalizedStatus, sortBy = "title", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            new("meter", "Meter"),
            BuildSortableColumn("severity", "Severity", normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { userId = identity.UserId, severity = normalizedSeverity, status = normalizedStatus, sortBy = "severity", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", "Status", normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { userId = identity.UserId, severity = normalizedSeverity, status = normalizedStatus, sortBy = "status", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("createdAt", "Created (IST)", normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { userId = identity.UserId, severity = normalizedSeverity, status = normalizedStatus, sortBy = "createdAt", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
        };

        var rows = new List<DataTableRowViewModel>();
        PaginationViewModel? pagination = null;
        var totalCount = 0;
        string? alertsError = null;

        if (!alertsResult.IsSuccess || alertsResult.Value is null)
        {
            alertsError = alertsResult.ErrorMessage ?? "The backend returned no alert data.";
        }
        else
        {
            var paged = alertsResult.Value;
            totalCount = paged.TotalCount;

            foreach (var a in paged.Items)
            {
                var rowActions = a.MeterId.HasValue
                    ? new[]
                    {
                        new DataTableActionViewModel(
                            "View Meter",
                            Url.Action(nameof(MeterDetails), new
                            {
                                id = a.MeterId.Value,
                                userId = identity.UserId,
                                returnUrl = Url.Action(nameof(Alerts), new { userId = identity.UserId, severity = normalizedSeverity, status = normalizedStatus, sortBy = normalizedSortBy, sortDir = normalizedSortDir, page = normalizedPage, pageSize = normalizedPageSize }),
                            }) ?? "#",
                            Icon: "eye"),
                    }
                    : null;

                rows.Add(new DataTableRowViewModel(
                    a.AlertId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["title"] = new(a.Title),
                        ["meter"] = new(string.IsNullOrWhiteSpace(a.MeterNumber) ? "Zone-wide" : a.MeterNumber),
                        ["severity"] = new(a.Severity, a.Severity),
                        ["status"] = new(a.Status, a.Status),
                        ["createdAt"] = new(FormatIstTimestamp(a.CreatedAt)),
                    },
                    rowActions));
            }

            pagination = BuildPagination(paged, p => Url.Action(nameof(Alerts), new
            {
                userId = identity.UserId,
                severity = normalizedSeverity,
                status = normalizedStatus,
                sortBy = normalizedSortBy,
                sortDir = normalizedSortDir,
                page = p,
                pageSize = normalizedPageSize,
            }) ?? "#");
        }

        var table = new DataTableViewModel
        {
            Caption = "Zone alerts",
            Columns = columns,
            Rows = rows,
            EmptyTitle = "No alerts found",
            EmptyDescription = "No operational alerts match the selected severity and status filters in your zone.",
            Pagination = pagination,
        };

        if (isPartial)
        {
            var showReset = normalizedSeverity is not null || normalizedStatus is not null || normalizedPageSize != 10;
            ErrorStateViewModel? regionError = alertsError is not null
                ? new ErrorStateViewModel("Alerts could not be loaded", alertsError, "Retry", Url.Action(nameof(Alerts), new { userId = identity.UserId, severity = normalizedSeverity, status = normalizedStatus, sortBy = normalizedSortBy, sortDir = normalizedSortDir, page = normalizedPage, pageSize = normalizedPageSize }))
                : null;

            return AsyncTablePartial(new AsyncTableRegionViewModel(
                regionError is null ? table : null,
                regionError,
                regionError is null ? $"{totalCount} alerts" : null,
                showReset,
                resetUrl));
        }

        var severityOptions = new List<SelectOptionViewModel>
        {
            new("", "All severities", string.IsNullOrWhiteSpace(normalizedSeverity)),
        };
        foreach (var s in allowedSeverities)
        {
            severityOptions.Add(new SelectOptionViewModel(s, s, string.Equals(normalizedSeverity, s, StringComparison.OrdinalIgnoreCase)));
        }

        var statusOptions = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(normalizedStatus)),
        };
        foreach (var s in allowedAlertStatuses)
        {
            statusOptions.Add(new SelectOptionViewModel(s, s, string.Equals(normalizedStatus, s, StringComparison.OrdinalIgnoreCase)));
        }

        return View(new ZoneAlertsViewModel
        {
            Identity = identity,
            AlertsError = alertsError,
            Header = header,
            AlertsTable = table,
            TotalCount = totalCount,
            Severity = normalizedSeverity,
            Status = normalizedStatus,
            SortBy = normalizedSortBy,
            SortDir = normalizedSortDir,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            HasActiveFilters = normalizedSeverity is not null || normalizedStatus is not null,
            ResetUrl = resetUrl,
            SeverityOptions = severityOptions,
            StatusOptions = statusOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
        });
    }

    [HttpGet]
    public async Task<IActionResult> Settings(
        int userId = 0,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "settings", cancellationToken);
        var header = new PageHeaderViewModel(
            "Zone Settings",
            "Configure consumption alert thresholds, abnormal reading rules, and notification channels.",
            "Zone Administration");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new ZoneSettingsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            return View(new ZoneSettingsViewModel
            {
                Identity = identity,
                ZoneScopeError = "The selected Zone Admin identity is not assigned to a development zone.",
                Header = header,
            });
        }

        var resetUrl = Url.Action(nameof(Settings), new { userId = identity.UserId }) ?? "/Zone/Settings";
        var settingsResult = await apiClient.GetZoneSettingDetailsByZoneAsync(zoneId, cancellationToken);
        if (!settingsResult.IsSuccess || settingsResult.Value is null)
        {
            return View(new ZoneSettingsViewModel
            {
                Identity = identity,
                Header = header,
                SettingsError = settingsResult.ErrorMessage ?? "Zone settings could not be loaded.",
                ResetUrl = resetUrl,
            });
        }

        var s = settingsResult.Value;
        return View(new ZoneSettingsViewModel
        {
            Identity = identity,
            Header = new PageHeaderViewModel(
                "Zone Settings",
                $"Alert thresholds and notification preferences for {s.ZoneName} Zone.",
                "Zone Administration"),
            ZoneName = s.ZoneName,
            ZoneStatus = s.ZoneStatus,
            ResetUrl = resetUrl,
            FormInput = new ZoneSettingsPreviewFormInput
            {
                HighConsumptionThreshold = s.HighConsumptionThreshold ?? 250m,
                LowConsumptionThreshold = s.LowConsumptionThreshold ?? 5m,
                AbnormalReadingFrequency = s.AbnormalReadingFrequency ?? 5,
                InactiveMeterDuration = s.InactiveMeterDuration ?? 1440,
                EmailNotifications = s.EmailNotifications ?? true,
                SmsNotifications = s.SmsNotifications ?? false,
            },
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ValidateSettingsPreview(
        int userId,
        [Bind(Prefix = "FormInput")] ZoneSettingsPreviewFormInput formInput,
        CancellationToken cancellationToken = default)
    {
        var identityResult = await LoadIdentityAsync(userId, "settings", cancellationToken);
        var header = new PageHeaderViewModel(
            "Zone Settings",
            "Configure consumption alert thresholds, abnormal reading rules, and notification channels.",
            "Zone Administration");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View("Settings", new ZoneSettingsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            return View("Settings", new ZoneSettingsViewModel
            {
                Identity = identity,
                ZoneScopeError = "The selected Zone Admin identity is not assigned to a development zone.",
                Header = header,
            });
        }

        if (formInput.HighConsumptionThreshold.HasValue
            && formInput.LowConsumptionThreshold.HasValue
            && formInput.LowConsumptionThreshold.Value >= formInput.HighConsumptionThreshold.Value)
        {
            ModelState.AddModelError(
                "FormInput.LowConsumptionThreshold",
                "Low consumption threshold must be less than high consumption threshold.");
        }

        var zoneResult = await apiClient.GetZoneAsync(zoneId, cancellationToken);
        var zoneName = zoneResult.Value?.ZoneName ?? $"Zone {zoneId}";
        var zoneStatus = zoneResult.Value?.Status ?? "Active";
        var resetUrl = Url.Action(nameof(Settings), new { userId = identity.UserId }) ?? "/Zone/Settings";

        if (!ModelState.IsValid)
        {
            var errors = ExtractFormErrors("FormInput.");
            return View("Settings", new ZoneSettingsViewModel
            {
                Identity = identity,
                Header = new PageHeaderViewModel("Zone Settings", $"Alert thresholds and notification preferences for {zoneName} Zone.", "Zone Administration"),
                ZoneName = zoneName,
                ZoneStatus = zoneStatus,
                ResetUrl = resetUrl,
                FormInput = formInput,
                FormErrors = errors,
                ValidationErrorSummary = "Please correct the highlighted threshold fields below.",
            });
        }

        var notice = $"Validation succeeded for {zoneName} zone settings (High: {formInput.HighConsumptionThreshold:N1} kWh, Low: {formInput.LowConsumptionThreshold:N1} kWh, Frequency: {formInput.AbnormalReadingFrequency}/hr, Inactive: {formInput.InactiveMeterDuration} min). Phase 1 preview only — no changes were saved.";

        return View("Settings", new ZoneSettingsViewModel
        {
            Identity = identity,
            Header = new PageHeaderViewModel("Zone Settings", $"Alert thresholds and notification preferences for {zoneName} Zone.", "Zone Administration"),
            ZoneName = zoneName,
            ZoneStatus = zoneStatus,
            ResetUrl = resetUrl,
            FormInput = formInput,
            PreviewNotice = notice,
        });
    }

    private async Task<ZoneMetersViewModel> BuildMetersViewModelAsync(
        UserApiResponse identity,
        int zoneId,
        string? search,
        string? status,
        string? sortBy,
        string? sortDir,
        int page,
        int pageSize,
        bool skipOwnersLookup,
        bool openFormModal,
        string formMode,
        ZoneMeterPreviewFormInput formInput,
        IReadOnlyDictionary<string, string> formErrors,
        string? previewNotice,
        CancellationToken cancellationToken)
    {
        var trimmedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedStatus = AllowedStatuses.FirstOrDefault(s => string.Equals(s, status?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedSortBy = NormalizeMeterSortBy(sortBy);
        var normalizedSortDir = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 10;

        var metersTask = apiClient.GetMetersPagedAsync(
            new MeterPagedApiQuery
            {
                ZoneId = zoneId,
                Search = trimmedSearch,
                Status = normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortBy is not null ? normalizedSortDir : null,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
            },
            cancellationToken);

        Task<ApiReadResult<IReadOnlyList<UserApiResponse>>>? ownersTask = skipOwnersLookup
            ? null
            : apiClient.GetUsersByZoneAsync(zoneId, cancellationToken);

        if (ownersTask is not null)
        {
            await Task.WhenAll(metersTask, ownersTask);
        }
        else
        {
            await metersTask;
        }

        var metersResult = metersTask.Result;
        var currentListUrl = Url.Action(nameof(Meters), new
        {
            userId = identity.UserId,
            search = trimmedSearch,
            status = normalizedStatus,
            sortBy = normalizedSortBy,
            sortDir = normalizedSortBy is not null ? normalizedSortDir : null,
            page = normalizedPage,
            pageSize = normalizedPageSize,
        }) ?? "/Zone/Meters";

        var resetUrl = Url.Action(nameof(Meters), new { userId = identity.UserId }) ?? "/Zone/Meters";

        var columns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("meterNumber", "Meter ID", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { userId = identity.UserId, search = trimmedSearch, status = normalizedStatus, sortBy = "meterNumber", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("ownerName", "Owner", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { userId = identity.UserId, search = trimmedSearch, status = normalizedStatus, sortBy = "ownerName", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", "Status", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { userId = identity.UserId, search = trimmedSearch, status = normalizedStatus, sortBy = "status", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("lastReading", "Last Reading", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { userId = identity.UserId, search = trimmedSearch, status = normalizedStatus, sortBy = "lastReading", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
        };

        var rows = new List<DataTableRowViewModel>();
        PaginationViewModel? pagination = null;
        var totalCount = 0;
        string? metersError = null;

        if (!metersResult.IsSuccess || metersResult.Value is null)
        {
            metersError = metersResult.ErrorMessage ?? "The backend returned no meter data.";
        }
        else
        {
            var paged = metersResult.Value;
            totalCount = paged.TotalCount;

            foreach (var m in paged.Items)
            {
                var isDeactivated = string.Equals(m.Status, "Deactivated", StringComparison.OrdinalIgnoreCase);
                var toggleAction = isDeactivated ? "Activate" : "Deactivate";
                var detailsUrl = Url.Action(nameof(MeterDetails), new
                {
                    id = m.MeterId,
                    userId = identity.UserId,
                    returnUrl = currentListUrl,
                }) ?? "#";

                rows.Add(new DataTableRowViewModel(
                    m.MeterId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["meterNumber"] = new(m.MeterNumber),
                        ["ownerName"] = new(m.OwnerName),
                        ["status"] = new(m.Status, m.Status),
                        ["lastReading"] = new(m.LastReading.HasValue ? $"{m.LastReading.Value.ToString("N2", CultureInfo.InvariantCulture)} kWh" : "—"),
                    },
                    [
                        new("View Details", detailsUrl, Icon: "eye"),
                        new("Edit", "#", DialogTarget: "zone-meter-form-modal", Icon: "pencil", DataAttributes: new Dictionary<string, string>
                        {
                            ["meter-edit-id"] = m.MeterId.ToString(CultureInfo.InvariantCulture),
                            ["meter-number"] = m.MeterNumber,
                            ["meter-owner-id"] = m.OwnerUserId.ToString(CultureInfo.InvariantCulture),
                            ["meter-tariff"] = m.TariffCategory ?? string.Empty,
                            ["meter-installed"] = m.InstalledDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
                            ["meter-address"] = m.Address ?? string.Empty,
                        }),
                        new(toggleAction, "#", Variant: isDeactivated ? null : "destructive", DialogTarget: "zone-meter-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                        {
                            ["meter-toggle-number"] = m.MeterNumber,
                            ["meter-toggle-action"] = toggleAction,
                        }),
                    ]));
            }

            pagination = BuildPagination(paged, p => Url.Action(nameof(Meters), new
            {
                userId = identity.UserId,
                search = trimmedSearch,
                status = normalizedStatus,
                sortBy = normalizedSortBy,
                sortDir = normalizedSortBy is not null ? normalizedSortDir : null,
                page = p,
                pageSize = normalizedPageSize,
            }) ?? "#");
        }

        var ownerOptions = new List<SelectOptionViewModel>
        {
            new("", "Select zone customer", !formInput.OwnerUserId.HasValue),
        };
        if (ownersTask?.Result is { IsSuccess: true, Value: not null } ownersRes)
        {
            foreach (var c in ownersRes.Value.Where(u => string.Equals(u.Role, "Consumer", StringComparison.OrdinalIgnoreCase)).OrderBy(u => u.FullName))
            {
                ownerOptions.Add(new SelectOptionViewModel(
                    c.UserId.ToString(CultureInfo.InvariantCulture),
                    $"{c.FullName} (#{c.UserId})",
                    formInput.OwnerUserId == c.UserId));
            }
        }

        var tariffOptions = new List<SelectOptionViewModel>
        {
            new("", "Select tariff category", string.IsNullOrWhiteSpace(formInput.TariffCategory)),
        };
        foreach (var t in AllowedTariffs)
        {
            tariffOptions.Add(new SelectOptionViewModel(t, t, string.Equals(formInput.TariffCategory, t, StringComparison.OrdinalIgnoreCase)));
        }

        return new ZoneMetersViewModel
        {
            Identity = identity,
            MetersError = metersError,
            Header = new PageHeaderViewModel(
                "Meter Management",
                "Manage smart meters, inspect readings, and preview meter registration in your zone.",
                "Zone Administration",
                "Add Meter",
                ActionDialogTarget: "zone-meter-form-modal"),
            MetersTable = new DataTableViewModel
            {
                Caption = "Zone meters",
                Columns = columns,
                Rows = rows,
                EmptyTitle = "No meters found",
                EmptyDescription = "Try clearing the search or status filter to view all meters in your zone.",
                Pagination = pagination,
            },
            TotalCount = totalCount,
            Search = trimmedSearch,
            Status = normalizedStatus,
            SortBy = normalizedSortBy,
            SortDir = normalizedSortBy is not null ? normalizedSortDir : null,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            HasActiveFilters = trimmedSearch is not null || normalizedStatus is not null,
            ResetUrl = resetUrl,
            StatusOptions = BuildStatusOptions(normalizedStatus),
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            OwnerOptions = ownerOptions,
            TariffOptions = tariffOptions,
            FormInput = formInput,
            FormErrors = formErrors,
            OpenFormModal = openFormModal,
            FormMode = formMode,
            PreviewNotice = previewNotice,
        };
    }

    private async Task<ZoneUsersViewModel> BuildUsersViewModelAsync(
        UserApiResponse identity,
        int zoneId,
        string? search,
        string? sortBy,
        string? sortDir,
        int page,
        int pageSize,
        bool openFormModal,
        string formMode,
        ZoneCustomerPreviewFormInput formInput,
        IReadOnlyDictionary<string, string> formErrors,
        string? previewNotice,
        CancellationToken cancellationToken)
    {
        var trimmedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedSortBy = NormalizeUserSortBy(sortBy);
        var normalizedSortDir = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 10;

        var usersResult = await apiClient.GetUsersPagedAsync(
            new UserPagedApiQuery
            {
                ZoneId = zoneId,
                Role = "Consumer",
                Search = trimmedSearch,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortBy is not null ? normalizedSortDir : null,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
            },
            cancellationToken);

        var currentListUrl = Url.Action(nameof(Users), new
        {
            userId = identity.UserId,
            search = trimmedSearch,
            sortBy = normalizedSortBy,
            sortDir = normalizedSortBy is not null ? normalizedSortDir : null,
            page = normalizedPage,
            pageSize = normalizedPageSize,
        }) ?? "/Zone/Users";

        var resetUrl = Url.Action(nameof(Users), new { userId = identity.UserId }) ?? "/Zone/Users";

        var columns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("userId", "Customer ID", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { userId = identity.UserId, search = trimmedSearch, sortBy = "userId", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("fullName", "Name", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { userId = identity.UserId, search = trimmedSearch, sortBy = "fullName", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("email", "Email", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { userId = identity.UserId, search = trimmedSearch, sortBy = "email", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            new("phone", "Phone"),
            BuildSortableColumn("meterCount", "Meters", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { userId = identity.UserId, search = trimmedSearch, sortBy = "meterCount", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", "Status", normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { userId = identity.UserId, search = trimmedSearch, sortBy = "status", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
        };

        var rows = new List<DataTableRowViewModel>();
        PaginationViewModel? pagination = null;
        var totalCount = 0;
        string? usersError = null;

        if (!usersResult.IsSuccess || usersResult.Value is null)
        {
            usersError = usersResult.ErrorMessage ?? "The backend returned no customer data.";
        }
        else
        {
            var paged = usersResult.Value;
            totalCount = paged.TotalCount;

            foreach (var u in paged.Items)
            {
                var detailsUrl = Url.Action(nameof(UserDetails), new
                {
                    id = u.UserId,
                    userId = identity.UserId,
                    returnUrl = currentListUrl,
                }) ?? "#";

                rows.Add(new DataTableRowViewModel(
                    u.UserId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["userId"] = new($"#{u.UserId}"),
                        ["fullName"] = new(u.FullName),
                        ["email"] = new(u.Email),
                        ["phone"] = new(string.IsNullOrWhiteSpace(u.Phone) ? "—" : u.Phone),
                        ["meterCount"] = new(u.MeterCount.ToString("N0", CultureInfo.InvariantCulture)),
                        ["status"] = new(u.Status, u.Status),
                    },
                    [
                        new("View", detailsUrl, Icon: "eye"),
                        new("Edit", "#", DialogTarget: "zone-customer-form-modal", Icon: "pencil", DataAttributes: new Dictionary<string, string>
                        {
                            ["customer-edit-id"] = u.UserId.ToString(CultureInfo.InvariantCulture),
                            ["customer-name"] = u.FullName,
                            ["customer-email"] = u.Email,
                            ["customer-phone"] = u.Phone ?? string.Empty,
                            ["customer-status"] = u.Status,
                        }),
                    ]));
            }

            pagination = BuildPagination(paged, p => Url.Action(nameof(Users), new
            {
                userId = identity.UserId,
                search = trimmedSearch,
                sortBy = normalizedSortBy,
                sortDir = normalizedSortBy is not null ? normalizedSortDir : null,
                page = p,
                pageSize = normalizedPageSize,
            }) ?? "#");
        }

        var statusOptions = new List<SelectOptionViewModel>();
        foreach (var s in AllowedStatuses)
        {
            statusOptions.Add(new SelectOptionViewModel(s, s, string.Equals(formInput.Status, s, StringComparison.OrdinalIgnoreCase)));
        }

        return new ZoneUsersViewModel
        {
            Identity = identity,
            UsersError = usersError,
            Header = new PageHeaderViewModel(
                "User Management",
                "Manage customers in your assigned zone and view their connected smart meters.",
                "Zone Administration",
                "Add Customer",
                ActionDialogTarget: "zone-customer-form-modal"),
            UsersTable = new DataTableViewModel
            {
                Caption = "Zone customers",
                Columns = columns,
                Rows = rows,
                EmptyTitle = "No customers found",
                EmptyDescription = "Try clearing the search query to view all customers in your zone.",
                Pagination = pagination,
            },
            TotalCount = totalCount,
            Search = trimmedSearch,
            SortBy = normalizedSortBy,
            SortDir = normalizedSortBy is not null ? normalizedSortDir : null,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            HasActiveFilters = trimmedSearch is not null,
            ResetUrl = resetUrl,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            StatusOptions = statusOptions,
            FormInput = formInput,
            FormErrors = formErrors,
            OpenFormModal = openFormModal,
            FormMode = formMode,
            PreviewNotice = previewNotice,
        };
    }

    private DataTableViewModel BuildReadingsTable(
        PagedApiResponse<MeterReadingListItemApiResponse> paged,
        int meterId,
        int userId,
        string selectedRange,
        string returnUrl)
    {
        var rows = paged.Items.Select(r => new DataTableRowViewModel(
            r.ReadingId.ToString(CultureInfo.InvariantCulture),
            new Dictionary<string, DataTableCellViewModel>
            {
                ["readingTime"] = new(FormatIstTimestamp(r.ReadingTime)),
                ["readingValue"] = new($"{r.ReadingValue.ToString("N2", CultureInfo.InvariantCulture)} kWh"),
                ["consumption"] = new(r.Consumption.HasValue ? $"{r.Consumption.Value.ToString("N2", CultureInfo.InvariantCulture)} kWh" : "—"),
                ["source"] = new(string.IsNullOrWhiteSpace(r.Source) ? "—" : r.Source),
                ["notes"] = new(string.IsNullOrWhiteSpace(r.Notes) ? "—" : r.Notes),
            })).ToArray();

        return new DataTableViewModel
        {
            Caption = "Recent meter readings",
            Columns =
            [
                new("readingTime", "Reading Time (IST)"),
                new("readingValue", "Meter Reading"),
                new("consumption", "Consumption"),
                new("source", "Source"),
                new("notes", "Notes"),
            ],
            Rows = rows,
            EmptyTitle = "No readings recorded",
            EmptyDescription = "No meter readings are available for this device yet.",
            Pagination = BuildPagination(paged, p => Url.Action(nameof(MeterDetails), new
            {
                id = meterId,
                userId,
                range = selectedRange,
                page = p,
                pageSize = paged.PageSize,
                returnUrl,
            }) ?? "#"),
        };
    }

    private static ChartConfigViewModel BuildMeterUsageChartConfig(
        ChartSeriesApiResponse series,
        IReadOnlyList<ChartPointApiResponse> points)
        => new(
            "line",
            points.Select(p => p.Label).ToArray(),
            [
                new ChartDatasetViewModel(
                    $"Current ({series.Unit})",
                    points.Select(p => p.CurrentKwh).ToArray(),
                    ColorToken: "--chart-1",
                    Fill: true),
                new ChartDatasetViewModel(
                    $"Previous ({series.Unit})",
                    points.Select(p => p.PreviousKwh).ToArray(),
                    ColorToken: "--chart-4",
                    Fill: false),
            ],
            series.Unit);

    private static ChartCardViewModel BuildDashboardChartCard(
        string title,
        string subtitle,
        string canvasId,
        IReadOnlyList<ZoneDashboardChartPointApiResponse> series,
        string unit,
        string selectedRange)
    {
        return new ChartCardViewModel(
            canvasId,
            title,
            subtitle,
            $"Zone consumption {selectedRange.ToLowerInvariant()} comparison chart in {unit}",
            new TimeRangeToggleViewModel("zone-dashboard-range", selectedRange, DashboardRanges),
            new ChartConfigViewModel(
                "line",
                series.Select(p => p.Label).ToArray(),
                [
                    new ChartDatasetViewModel(
                        $"Current ({unit})",
                        series.Select(p => p.CurrentKwh).ToArray(),
                        ColorToken: "--chart-1",
                        Fill: true),
                    new ChartDatasetViewModel(
                        $"Previous ({unit})",
                        series.Select(p => p.PreviousKwh).ToArray(),
                        ColorToken: "--chart-4",
                        Fill: false),
                ],
                unit));
    }

    private static string BuildUsageHint(ZoneDashboardApiResponse d)
    {
        if (!d.HasConsumptionData)
        {
            return "No consumption data available";
        }

        var parts = new List<string>();
        if (d.UsageDeltaPercent.HasValue)
        {
            var sign = d.UsageDeltaPercent.Value >= 0 ? "+" : "";
            var vsLabel = string.IsNullOrWhiteSpace(d.ComparisonPeriodLabel) ? "prior period" : d.ComparisonPeriodLabel;
            parts.Add($"{sign}{d.UsageDeltaPercent.Value.ToString("N1", CultureInfo.InvariantCulture)}% vs {vsLabel}");
        }

        var periodPrefix = d.IsCurrentMonthPartial ? "Partial" : "Period";
        if (!string.IsNullOrWhiteSpace(d.CurrentPeriodLabel))
        {
            parts.Add($"{periodPrefix}: {d.CurrentPeriodLabel}");
        }

        parts.Add($"{d.CurrentTotalKwh.ToString("N0", CultureInfo.InvariantCulture)} {d.Unit} total");
        return string.Join(" · ", parts);
    }

    private static DataTableColumnViewModel BuildSortableColumn(
        string key,
        string label,
        string? activeSortBy,
        string activeSortDir,
        Func<string, string> urlBuilder)
    {
        var isActive = string.Equals(activeSortBy, key, StringComparison.OrdinalIgnoreCase);
        var nextDir = isActive && activeSortDir == "asc" ? "desc" : "asc";
        return new DataTableColumnViewModel(
            key,
            label,
            Sortable: true,
            SortUrl: urlBuilder(nextDir),
            SortDirection: isActive ? activeSortDir : null);
    }

    private static PaginationViewModel? BuildPagination<T>(PagedApiResponse<T> paged, Func<int, string> pageUrlBuilder)
    {
        if (paged.TotalPages <= 1 && paged.TotalCount <= paged.PageSize)
        {
            return null;
        }

        var startPage = Math.Max(1, paged.Page - 2);
        var endPage = Math.Min(paged.TotalPages, paged.Page + 2);
        var links = Enumerable.Range(startPage, Math.Max(0, endPage - startPage + 1))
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

    private static IReadOnlyList<SelectOptionViewModel> BuildStatusOptions(string? selectedStatus)
    {
        var list = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(selectedStatus)),
        };
        foreach (var s in AllowedStatuses)
        {
            list.Add(new SelectOptionViewModel(s, s, string.Equals(selectedStatus, s, StringComparison.OrdinalIgnoreCase)));
        }
        return list;
    }

    private static IReadOnlyList<SelectOptionViewModel> BuildPageSizeOptions(int selectedSize)
        => AllowedPageSizes
            .Select(size => new SelectOptionViewModel(
                size.ToString(CultureInfo.InvariantCulture),
                $"{size} / page",
                size == selectedSize))
            .ToArray();

    private Dictionary<string, string> ExtractFormErrors(string prefix)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, entry) in ModelState)
        {
            var firstError = entry.Errors.FirstOrDefault()?.ErrorMessage;
            if (string.IsNullOrWhiteSpace(firstError))
            {
                continue;
            }

            var shortKey = key.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? key[prefix.Length..]
                : key;
            errors[shortKey] = firstError;
        }
        return errors;
    }

    private static string NormalizeRange(string? range, string[] allowed, string fallback)
        => allowed.FirstOrDefault(r => string.Equals(r, range?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? fallback;

    private static string? NormalizeMeterSortBy(string? sortBy)
        => sortBy?.Trim().ToLowerInvariant() switch
        {
            "meternumber" => "meterNumber",
            "ownername" => "ownerName",
            "status" => "status",
            "lastreading" => "lastReading",
            _ => null,
        };

    private static string? NormalizeUserSortBy(string? sortBy)
        => sortBy?.Trim().ToLowerInvariant() switch
        {
            "userid" => "userId",
            "fullname" => "fullName",
            "email" => "email",
            "metercount" => "meterCount",
            "status" => "status",
            _ => null,
        };

    private static string? NormalizeReportSortBy(string? sortBy)
        => sortBy?.Trim().ToLowerInvariant() switch
        {
            "meternumber" => "meterNumber",
            "ownername" => "ownerName",
            "status" => "status",
            "totalconsumptionkwh" => "totalConsumptionKwh",
            "averagedailykwh" => "averageDailyKwh",
            "readingcount" => "readingCount",
            _ => null,
        };

    private static string? NormalizeAlertSortBy(string? sortBy)
        => sortBy?.Trim().ToLowerInvariant() switch
        {
            "title" => "title",
            "severity" => "severity",
            "status" => "status",
            "createdat" => "createdAt",
            _ => null,
        };

    private Task<ApiReadResult<UserApiResponse>> LoadIdentityAsync(
        int? userId,
        string activeKey,
        CancellationToken cancellationToken)
    {
        _ = userId;
        _ = cancellationToken;

        var authUser = currentUserAccessor.GetCurrentUser();
        var user = currentUserAccessor.ToUserApiResponse();
        var identityResult = user is not null
            ? ApiReadResult<UserApiResponse>.Success(user)
            : ApiReadResult<UserApiResponse>.Failure("Authenticated user session is unavailable.", StatusCodes.Status401Unauthorized);

        var navigation = RoleNavigationCatalog.Create(authUser, activeKey);
        ViewData["RoleNavigation"] = navigation;

        return Task.FromResult(identityResult);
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
        return ist.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
    }
}
