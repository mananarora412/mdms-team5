using System.Globalization;
using MDMS.Web;
using MDMS.Web.Helpers;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using MDMS.Web.Services.Formatting;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace MDMS.Web.Controllers;

[Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
public sealed class EnterpriseController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor,
    EnterpriseFormatting enterpriseFormatting,
    IStringLocalizer<SharedResource> L) : Controller
{
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitMeterCommands([FromForm] string commandType, [FromForm] int[] meterIds, [FromForm] int userId = 0, [FromForm] string? search = null, [FromForm] int? zoneId = null, [FromForm] string? status = null, [FromForm] string? sortBy = null, [FromForm] string? sortDir = null, [FromForm] int page = 1, [FromForm] int pageSize = 10, CancellationToken cancellationToken = default)
    {
        var ids = meterIds.Where(id => id > 0).Distinct().Take(201).ToArray();
        if (ids.Length is 0 or > 200 || commandType is not ("PingMeter" or "RequestLatestReading"))
        {
            TempData["EnterpriseErrorMessage"] = "Command submission failed: choose up to 200 meters and a supported command.";
            return RedirectToAction(nameof(Meters), new { userId, search, zoneId, status, sortBy, sortDir, page, pageSize });
        }

        var result = await apiClient.SubmitBulkMeterCommandAsync(new SubmitBulkMeterCommandApiRequest(commandType, ids), cancellationToken);
        TempData[result.IsSuccess && result.Value is not null ? "EnterpriseStatusMessage" : "EnterpriseErrorMessage"] = result.IsSuccess && result.Value is not null
            ? $"Batch {result.Value.RequestId} submitted for {result.Value.TotalCount} meters. Execution status is shown in Meter Inventory."
            : $"Command submission failed: {result.ErrorMessage ?? "The command could not be submitted."}";
        return RedirectToAction(nameof(Meters), new { userId, search, zoneId, status, sortBy, sortDir, page, pageSize, commandRequestId = result.IsSuccess ? result.Value?.RequestId : null });
    }

    private const string AsyncTablePartialHeader = "X-MDMS-Table-Partial";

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
    public Task<IActionResult> Billing(string? search = null, string? status = null, DateOnly? from = null, DateOnly? to = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
        => BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, null, null, null, cancellationToken: cancellationToken);

    [HttpGet]
    public async Task<IActionResult> BillDetails(int id, string? search = null, string? status = null, DateOnly? from = null, DateOnly? to = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return NotFound();
        var identityResult = await LoadIdentityAsync(null, "billing", cancellationToken);
        if (!identityResult.IsSuccess || identityResult.Value is null) return Forbid();
        var result = await apiClient.GetBillDetailsAsync(id, cancellationToken: cancellationToken);
        if (!result.IsSuccess || result.Value is null) return StatusCode(result.StatusCode ?? StatusCodes.Status502BadGateway, result.ErrorMessage);
        var returnUrl = Url.Action(nameof(Billing), new { search, status, from, to, sortBy, sortDir, page, pageSize }) ?? Url.Action(nameof(Billing))!;
        return View("BillDetails", new EnterpriseBillDetailsViewModel(result.Value, returnUrl));
    }

    [HttpGet]
    public async Task<IActionResult> BillingMeterOptions(string? search = null, CancellationToken cancellationToken = default)
    {
        var result = await apiClient.GetMetersPagedAsync(new MeterPagedApiQuery
        {
            Page = 1, PageSize = 50, Search = string.IsNullOrWhiteSpace(search) ? null : search.Trim(),
            SortBy = "meterNumber", SortDir = "asc",
        }, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
            return StatusCode(result.StatusCode ?? StatusCodes.Status502BadGateway, new { error = result.ErrorMessage ?? "Meters could not be loaded." });
        return Json(result.Value.Items.Select(meter => new
        {
            meterId = meter.MeterId,
            meterNumber = meter.MeterNumber,
            consumer = meter.OwnerName,
            zone = meter.ZoneName,
        }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreviewBillGeneration([Bind(Prefix = "")] EnterpriseBillGenerationForm form, string? search = null, string? status = null, DateOnly? from = null, DateOnly? to = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        if (!DateTime.TryParseExact(form.BillingMonth, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, null, "Choose a valid billing month (YYYY-MM).", cancellationToken: cancellationToken);
        if (!TryGetGenerationMeterIds(form, out var meterIds))
            return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, null, "Enter positive meter IDs separated by commas.", cancellationToken: cancellationToken);
        var result = await apiClient.GenerateBillsAsync(new GenerateBillsApiRequest(form.BillingMonth, meterIds, DryRun: true), cancellationToken);
        if (!result.IsSuccess || result.Value is null)
            return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, null, result.ErrorMessage ?? "Billing preview failed.", cancellationToken: cancellationToken);
        return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, result.Value, null, cancellationToken: cancellationToken);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> GenerateBills([Bind(Prefix = "")] EnterpriseBillGenerationForm form, string? search = null, string? status = null, DateOnly? from = null, DateOnly? to = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        if (!DateTime.TryParseExact(form.BillingMonth, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, null, "Choose a valid billing month (YYYY-MM).", cancellationToken: cancellationToken);
        if (!TryGetGenerationMeterIds(form, out var meterIds))
            return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, null, "Enter positive meter IDs separated by commas.", cancellationToken: cancellationToken);
        var result = await apiClient.GenerateBillsAsync(new GenerateBillsApiRequest(form.BillingMonth, meterIds, DryRun: false), cancellationToken);
        if (!result.IsSuccess || result.Value is null)
            return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, null, result.ErrorMessage ?? "Bill generation failed.", cancellationToken: cancellationToken);
        return await BuildEnterpriseBillingViewAsync(search, status, from, to, sortBy, sortDir, page, pageSize, null, form, null, null, result.Value, cancellationToken);
    }

    [HttpGet]
    public async Task<IActionResult> BillPdf(int id, CancellationToken cancellationToken = default)
    {
        if (id <= 0) return NotFound();
        var result = await apiClient.DownloadBillPdfAsync(id, cancellationToken);
        if (!result.IsSuccess || result.Value is null) return StatusCode(result.StatusCode ?? StatusCodes.Status502BadGateway, result.ErrorMessage);
        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    private static bool TryParseGenerationMeterIds(string? value, out IReadOnlyList<int>? meterIds)
    {
        meterIds = null;
        if (string.IsNullOrWhiteSpace(value)) return true;
        var parts = value.Split(',', StringSplitOptions.TrimEntries);
        var parsed = new List<int>(parts.Length);
        foreach (var part in parts)
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0) return false;
            parsed.Add(id);
        }
        meterIds = parsed;
        return true;
    }

    private static bool TryGetGenerationMeterIds(EnterpriseBillGenerationForm form, out IReadOnlyList<int>? meterIds)
    {
        meterIds = null;
        if (form.GenerationScope == "all") return true;
        return form.GenerationScope == "selected"
            && TryParseGenerationMeterIds(form.MeterIds, out meterIds)
            && meterIds is { Count: > 0 };
    }

    private async Task<IActionResult> BuildEnterpriseBillingViewAsync(
        string? search, string? status, DateOnly? from, DateOnly? to, string? sortBy, string? sortDir,
        int page, int pageSize, int? detailBillId, EnterpriseBillGenerationForm? generationForm,
        GenerateBillsApiResponse? preview, string? generationError, GenerateBillsApiResponse? generationResult = null,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(null, "billing", cancellationToken);
        var header = new PageHeaderViewModel("Billing Management", "Review organization-wide bills and generate monthly statements.", "Enterprise");
        if (!identityResult.IsSuccess || identityResult.Value is null)
            return View("Billing", new EnterpriseBillingViewModel { IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.", Header = header });

        var pageNumber = Math.Max(1, page);
        var normalizedPageSize = pageSize is 10 or 25 or 50 ? pageSize : 10;
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedStatus = string.IsNullOrWhiteSpace(status) || status.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : status.Trim();
        var normalizedSort = string.IsNullOrWhiteSpace(sortBy) ? "billingMonth" : sortBy.Trim();
        var normalizedDir = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
        string SortUrl(string column) => Url.Action(nameof(Billing), new { search = normalizedSearch, status = normalizedStatus, from, to, sortBy = column, sortDir = NextSortDir(normalizedSort, normalizedDir, column), page = 1, pageSize = normalizedPageSize }) ?? "#";
        string PageUrl(int target) => Url.Action(nameof(Billing), new { search = normalizedSearch, status = normalizedStatus, from, to, sortBy = normalizedSort, sortDir = normalizedDir, page = target, pageSize = normalizedPageSize }) ?? "#";
        var resetUrl = Url.Action(nameof(Billing)) ?? "#";
        var billsResult = await apiClient.GetBillsPagedAsync(new BillPagedApiQuery
        {
            Page = pageNumber, PageSize = normalizedPageSize, Search = normalizedSearch, Status = normalizedStatus,
            From = from, To = to, SortBy = normalizedSort, SortDir = normalizedDir,
        }, cancellationToken);
        var bills = billsResult.Value;
        var table = new DataTableViewModel
        {
            Caption = "Enterprise bills",
            Columns =
            [
                new("meter", "Meter", Sortable: true, SortUrl: SortUrl("meterNumber"), SortDirection: ActiveSortDir(normalizedSort, normalizedDir, "meterNumber")),
                new("consumer", "Consumer", Sortable: true, SortUrl: SortUrl("customerName"), SortDirection: ActiveSortDir(normalizedSort, normalizedDir, "customerName")),
                new("zone", "Zone", Sortable: true, SortUrl: SortUrl("zoneName"), SortDirection: ActiveSortDir(normalizedSort, normalizedDir, "zoneName")),
                new("period", "Billing Period", Sortable: true, SortUrl: SortUrl("billingMonth"), SortDirection: ActiveSortDir(normalizedSort, normalizedDir, "billingMonth")),
                new("amount", "Amount", Sortable: true, SortUrl: SortUrl("totalAmount"), SortDirection: ActiveSortDir(normalizedSort, normalizedDir, "totalAmount")),
                new("due", "Due Date", Sortable: true, SortUrl: SortUrl("dueDate"), SortDirection: ActiveSortDir(normalizedSort, normalizedDir, "dueDate")),
                new("status", "Payment Status", Sortable: true, SortUrl: SortUrl("status"), SortDirection: ActiveSortDir(normalizedSort, normalizedDir, "status")),
            ],
            Rows = (bills?.Items ?? []).Select(bill => new DataTableRowViewModel(
                bill.BillId.ToString(CultureInfo.InvariantCulture),
                new Dictionary<string, DataTableCellViewModel>
                {
                    ["meter"] = new(bill.MeterNumber ?? (bill.MeterId.HasValue ? $"Meter {bill.MeterId}" : "—")),
                    ["consumer"] = new(bill.CustomerName), ["zone"] = new(bill.ZoneName ?? "—"),
                    ["period"] = new(bill.BillingMonth.ToString("MMM yyyy", CultureInfo.CurrentCulture)),
                    ["amount"] = new(enterpriseFormatting.FormatCurrency(bill.TotalAmount, bill.Currency)),
                    ["due"] = new(enterpriseFormatting.FormatDate(bill.DueDate)), ["status"] = new(bill.Status, bill.Status),
                },
                [new("View details", Url.Action(nameof(BillDetails), new { id = bill.BillId, search = normalizedSearch, status = normalizedStatus, from, to, sortBy = normalizedSort, sortDir = normalizedDir, page = pageNumber, pageSize = normalizedPageSize }) ?? "#", Icon: "eye")])).ToArray(),
            EmptyTitle = "No bills found", EmptyDescription = "No bills match the current filters.",
            Pagination = bills is not null ? BuildPagination(bills, PageUrl) : null,
        };
        if (isPartial) return AsyncTablePartial(new AsyncTableRegionViewModel(table, billsResult.IsSuccess ? null : new ErrorStateViewModel("Bills unavailable", billsResult.ErrorMessage ?? "The backend returned no bill data."), $"{bills?.TotalCount ?? 0} bills", normalizedSearch is not null || normalizedStatus is not null || from.HasValue || to.HasValue, resetUrl));

        return View("Billing", new EnterpriseBillingViewModel
        {
            Identity = identityResult.Value, Header = header, BillsError = billsResult.IsSuccess ? null : billsResult.ErrorMessage,
            Search = normalizedSearch, Status = normalizedStatus, From = from, To = to, SortBy = normalizedSort, SortDir = normalizedDir,
            Page = pageNumber, PageSize = normalizedPageSize, TotalCount = bills?.TotalCount ?? 0, ResetUrl = resetUrl, BillsTable = table,
            GenerationForm = generationForm ?? new EnterpriseBillGenerationForm { BillingMonth = DateTime.Today.AddMonths(-1).ToString("yyyy-MM", CultureInfo.InvariantCulture) },
            GenerationPreview = preview, GenerationError = generationError,
            BillingMonthError = generationError?.Contains("billing month", StringComparison.OrdinalIgnoreCase) == true ? generationError : null,
            MeterSelectionError = generationError?.Contains("meter", StringComparison.OrdinalIgnoreCase) == true ? generationError : null,
            GenerationResult = generationResult,
            SelectedMeterIds = TryParseGenerationMeterIds(generationForm?.MeterIds, out var selectedMeterIds) && selectedMeterIds is not null ? selectedMeterIds : [],
            GenerationMeters = (await apiClient.GetMetersPagedAsync(new MeterPagedApiQuery { Page = 1, PageSize = 50, Search = null, SortBy = "meterNumber", SortDir = "asc" }, cancellationToken)).Value?.Items ?? [],
        });
    }

    [HttpGet]
    public async Task<IActionResult> Dashboard(
        string? timeRange = null,
        string? heatmapRange = null,
        CancellationToken cancellationToken = default)
    {
        var selectedTimeRange = new[] { "Week", "Month", "Year" }
            .FirstOrDefault(range => string.Equals(range, timeRange?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Month";
        var selectedHeatmapRange = new[] { "Month", "Year" }
            .FirstOrDefault(range => string.Equals(range, heatmapRange?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "Month";
        var identityResult = await LoadIdentityAsync(userId: null, "dashboard", cancellationToken);
        var header = new PageHeaderViewModel(
            L["Pages_EnterpriseDashboard"].Value,
            L["Pages_EnterpriseDashboardSubtitle"].Value,
            L["Pages_EnterpriseOverview"].Value);

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View(new EnterpriseDashboardViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? L["Common_IdentityNotReturned"].Value,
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
        var comparisonTask = apiClient.GetZoneComparisonReportAsync(selectedTimeRange, cancellationToken: cancellationToken);
        var mapTask = apiClient.GetEnterpriseMapSummaryAsync(cancellationToken);
        var heatmapTask = apiClient.GetEnterpriseConsumptionHeatmapAsync(selectedHeatmapRange, cancellationToken);
        await Task.WhenAll(comparisonTask, mapTask, heatmapTask);
        var comparisonResult = comparisonTask.Result;
        var mapResult = mapTask.Result;
        var heatmapResult = heatmapTask.Result;
        var periodLinks = new[] { "Week", "Month", "Year" }.Select(range => new PeriodLinkViewModel(
            range,
            L[$"Common_{range}"].Value,
            Url.Action(nameof(Dashboard), new { timeRange = range, heatmapRange = selectedHeatmapRange }) ?? "#",
            string.Equals(range, selectedTimeRange, StringComparison.OrdinalIgnoreCase))).ToArray();
        var heatmapPeriodLinks = new[] { "Month", "Year" }.Select(range => new PeriodLinkViewModel(
            range,
            L[$"Common_{range}"].Value,
            Url.Action(nameof(Dashboard), new { timeRange = selectedTimeRange, heatmapRange = range }) ?? "#",
            string.Equals(range, selectedHeatmapRange, StringComparison.OrdinalIgnoreCase))).ToArray();
        var zonesUrl = Url.Action(nameof(Zones), new { userId = identityResult.Value.UserId });
        var metersUrl = Url.Action(nameof(Meters), new { userId = identityResult.Value.UserId });
        var alertsUrl = Url.Action(nameof(Alerts));

        var culture = CultureInfo.CurrentCulture;
        var kpiCards = new List<StatCardViewModel>
        {
            new(
                L["Enterprise_TotalZones"].Value,
                dashboard.TotalZones.ToString("N0", culture),
                L["Enterprise_TotalZonesCaption", dashboard.ActiveZones, dashboard.DeactivatedZones].Value,
                zonesUrl,
                Icon: "building"),
            new(
                L["Enterprise_TotalMeters"].Value,
                dashboard.TotalMeters.ToString("N0", culture),
                L["Enterprise_TotalMetersCaption", dashboard.ActiveMeters, dashboard.PendingMeters, dashboard.DeactivatedMeters].Value,
                metersUrl,
                Icon: "gauge"),
            new(
                L["Enterprise_CriticalAlerts"].Value,
                dashboard.TotalCriticalAlerts.ToString("N0", culture),
                L["Enterprise_CriticalAlertsCaption", dashboard.PendingCriticalAlerts, dashboard.OpenCriticalAlerts, dashboard.AcknowledgedCriticalAlerts].Value,
                alertsUrl,
                Icon: "alert-triangle",
                Tone: dashboard.OpenCriticalAlerts > 0 ? "alert" : null),
        };

        var comparison = comparisonResult.Value;
        var zoneComparisons = comparison?.Zones ?? [];
        var hasChartData = comparisonResult.IsSuccess && comparison is { HasData: true } && zoneComparisons.Any(z => z.HasData);
        var currentRange = comparison is not null ? ChartContextHelper.FormatDateRange(comparison.From, comparison.To, culture) : null;
        var prevRange = comparison is not null ? ChartContextHelper.FormatDateRange(comparison.PreviousFrom, comparison.PreviousTo, culture) : null;
        var consumptionSubtitle = comparison is not null
            ? $"Total consumption ({comparison.Unit})"
            : "Total consumption (kWh)";

        ChartCardViewModel? consumptionChart = null;
        if (hasChartData)
        {
            var labels = zoneComparisons.Select(z => z.ZoneName).ToArray();
            var currentValues = zoneComparisons.Select(z => z.HasData ? z.CurrentTotalKwh : 0m).ToArray();
            var previousValues = zoneComparisons.Select(z => z.HasData ? z.PreviousTotalKwh : 0m).ToArray();
            consumptionChart = new ChartCardViewModel(
                CanvasId: "enterprise-zone-consumption-chart",
                Title: L["Enterprise_ConsumptionByZone"].Value,
                Subtitle: consumptionSubtitle,
                AccessibleDescription: L["Enterprise_ConsumptionByZone"].Value,
                Chart: new ChartConfigViewModel(
                    Type: "bar",
                    Labels: labels,
                    Datasets:
                    [
                        new ChartDatasetViewModel(
                            Label: currentRange is not null ? $"{L["EndUser_CurrentPeriod"].Value} ({currentRange})" : L["EndUser_CurrentPeriod"].Value,
                            Data: currentValues,
                            ColorIndex: 1),
                        new ChartDatasetViewModel(
                            Label: prevRange is not null ? $"{L["EndUser_PreviousPeriod"].Value} ({prevRange})" : L["EndUser_PreviousPeriod"].Value,
                            Data: previousValues,
                            ColorIndex: 4)
                    ],
                    Unit: comparison!.Unit,
                    ShowLegend: true));
        }

        var recentAlerts = dashboard.RecentCriticalAlerts ?? [];
        var alertsTable = new DataTableViewModel
        {
            Caption = L["Enterprise_RecentCriticalAlertsDesc"].Value,
            Columns =
            [
                new("title", L["Zone_AlertColumn"].Value),
                new("zone", L["Common_Zone"].Value),
                new("meter", L["EndUser_MeterLabel"].Value),
                new("severity", L["Zone_Severity"].Value),
                new("status", L["Common_Status"].Value),
                new("createdAt", L["Enterprise_Created"].Value),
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
            EmptyTitle = L["Enterprise_NoCriticalAlertsTitle"].Value,
            EmptyDescription = L["Enterprise_NoCriticalAlertsDesc"].Value,
        };

        return View(new EnterpriseDashboardViewModel
        {
            Identity = identityResult.Value,
            Header = header,
            SelectedTimeRange = selectedTimeRange,
            PeriodLinks = periodLinks,
            ChartError = comparisonResult.IsSuccess ? null : comparisonResult.ErrorMessage ?? "Consumption comparison could not be loaded.",
            MapError = mapResult.IsSuccess ? null : mapResult.ErrorMessage ?? "Zone map data could not be loaded.",
            MapSummary = mapResult.Value,
            KpiCards = kpiCards,
            ConsumptionChart = consumptionChart,
            HasConsumptionData = hasChartData,
            ConsumptionSubtitle = consumptionSubtitle,
            RecentAlertsTable = alertsTable,
            ViewAllAlertsUrl = alertsUrl,
            SelectedHeatmapRange = selectedHeatmapRange,
            HeatmapPeriodLinks = heatmapPeriodLinks,
            HeatmapError = heatmapResult.IsSuccess ? null : heatmapResult.ErrorMessage ?? "Zone consumption heat-map could not be loaded.",
            Heatmap = heatmapResult.Value,
        });
    }

    [HttpGet]
    public async Task<IActionResult> ZoneMetersJson(int zoneId, CancellationToken cancellationToken)
    {
        if (zoneId <= 0)
        {
            return BadRequest(new { message = "A valid zoneId is required." });
        }

        var result = await apiClient.GetMetersPagedAsync(
            new MeterPagedApiQuery
            {
                ZoneId = zoneId,
                Page = 1,
                PageSize = 100,
                SortBy = "meterNumber",
                SortDir = "asc",
            },
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            return StatusCode(502, new { message = result.ErrorMessage ?? "Unable to load meters for this zone." });
        }

        return Json(new
        {
            items = result.Value.Items.Select(m => new
            {
                m.MeterId,
                m.MeterNumber,
                m.OwnerName,
                m.Address,
                m.Status,
                m.TariffCategory,
                m.LastReading,
                m.Latitude,
                m.Longitude,
            }),
            totalCount = result.Value.TotalCount,
        });
    }

    [HttpGet]
    public Task<IActionResult> Zones(
        int userId = 0,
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

        if (!formInput.CreateNewAdmin && !formInput.AdminUserId.HasValue)
        {
            const string message = "Select a Zone Admin or choose to create one.";
            ModelState.AddModelError("FormInput.AdminUserId", message);
            return await BuildZonesViewAsync(userId, search, status, sortBy, sortDir, page, pageSize, formInput, new Dictionary<string, string> { ["AdminUserId"] = message }, true, null, cancellationToken);
        }

        if (formInput.CreateNewAdmin)
        {
            var newAdminErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (formInput.ZoneId.HasValue)
            {
                const string message = "A new administrator can only be provisioned when creating a zone.";
                ModelState.AddModelError("FormInput.AdminUserId", message);
                newAdminErrors["AdminUserId"] = message;
            }
            if (string.IsNullOrWhiteSpace(formInput.NewAdminFullName))
            {
                const string message = "Enter the new Zone Admin's full name.";
                ModelState.AddModelError("FormInput.NewAdminFullName", message);
                newAdminErrors["NewAdminFullName"] = message;
            }
            if (string.IsNullOrWhiteSpace(formInput.NewAdminEmail))
            {
                const string message = "Enter a valid email address for the new Zone Admin.";
                ModelState.AddModelError("FormInput.NewAdminEmail", message);
                newAdminErrors["NewAdminEmail"] = message;
            }
            if (newAdminErrors.Count > 0)
            {
                return await BuildZonesViewAsync(userId, search, status, sortBy, sortDir, page, pageSize, formInput, newAdminErrors, true, null, cancellationToken);
            }
        }

        var existingCoordinates = formInput.ZoneId is > 0
            ? await apiClient.GetEnterpriseMapSummaryAsync(cancellationToken)
            : null;
        var existingCoordinate = existingCoordinates?.Value?.Zones.FirstOrDefault(zone => zone.ZoneId == formInput.ZoneId);
        if (formInput.ZoneId is > 0 && (existingCoordinates is not { IsSuccess: true, Value: not null } || existingCoordinate is null))
        {
            var message = existingCoordinates?.ErrorMessage ?? "Zone coordinates could not be loaded, so the update was stopped to preserve them.";
            return await BuildZonesViewAsync(userId, search, status, sortBy, sortDir, page, pageSize, formInput, new Dictionary<string, string> { ["ZoneName"] = message }, true, null, cancellationToken);
        }
        ApiReadResult<ZoneMutationApiResponse> result = formInput.ZoneId is > 0
            ? await apiClient.UpdateZoneAsync(formInput.ZoneId.Value, new UpdateZoneApiRequest(formInput.ZoneName.Trim(), formInput.Location.Trim(), formInput.Pincode.Trim(), formInput.Description?.Trim(), formInput.Latitude ?? existingCoordinate?.Latitude, formInput.Longitude ?? existingCoordinate?.Longitude, formInput.AdminUserId), cancellationToken)
            : await apiClient.CreateZoneAsync(new CreateZoneApiRequest(formInput.ZoneName.Trim(), formInput.Location.Trim(), formInput.Pincode.Trim(), formInput.Description?.Trim(), formInput.Latitude, formInput.Longitude, formInput.CreateNewAdmin ? null : formInput.AdminUserId, formInput.CreateNewAdmin ? new ZoneAdminInlineApiRequest(formInput.NewAdminFullName!.Trim(), formInput.NewAdminEmail!.Trim(), formInput.NewAdminPhone?.Trim(), "razor") : null), cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            if (result.ValidationErrors is { Count: > 0 })
            {
                foreach (var (field, messages) in result.ValidationErrors)
                    ModelState.AddModelError($"FormInput.{field}", messages.FirstOrDefault() ?? "Check this value.");
            }
            else ModelState.AddModelError(string.Empty, result.ErrorMessage ?? "The zone could not be saved.");
            var errors = ModelState.Where(entry => entry.Value?.Errors.Count > 0).ToDictionary(
                entry => entry.Key.StartsWith("FormInput.", StringComparison.OrdinalIgnoreCase) ? entry.Key["FormInput.".Length..] : entry.Key,
                entry => entry.Value!.Errors[0].ErrorMessage,
                StringComparer.OrdinalIgnoreCase);
            return await BuildZonesViewAsync(userId, search, status, sortBy, sortDir, page, pageSize, formInput, errors, true, null, cancellationToken);
        }

        TempData["EnterpriseStatusMessage"] = formInput.ZoneId.HasValue ? "Zone changes were saved." : "Zone was created.";
        if (!string.IsNullOrWhiteSpace(result.Value.AdminEmailDeliveryStatus))
            TempData["EnterpriseStatusMessage"] += $" Administrator setup email status: {result.Value.AdminEmailDeliveryStatus}. {result.Value.AdminEmailDeliveryMessage}";
        return RedirectToAction(nameof(Zones), new { userId, search, status, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateZoneStatus(int zoneId, string status, int userId = 0, string? search = null, string? zoneStatusFilter = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        if (status is not ("Active" or "Deactivated")) return BadRequest();
        var result = await apiClient.UpdateZoneStatusAsync(zoneId, new UpdateStatusApiRequest(status, "Changed by Enterprise Admin"), cancellationToken);
        if (!result.IsSuccess) TempData["EnterpriseErrorMessage"] = result.ErrorMessage ?? "The zone status could not be updated.";
        else TempData["EnterpriseStatusMessage"] = $"Zone status updated. {result.Value!.AffectedMeterCount} meter(s) were affected.";
        return RedirectToAction(nameof(Zones), new { userId, search, status = zoneStatusFilter, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateMeterStatus(int meterId, string status, int userId = 0, string? search = null, int? zoneId = null, string? meterStatusFilter = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, CancellationToken cancellationToken = default)
    {
        if (status is not ("Active" or "Deactivated")) return BadRequest();
        var result = await apiClient.UpdateMeterStatusAsync(meterId, new UpdateStatusApiRequest(status, "Changed by Enterprise Admin"), cancellationToken);
        if (!result.IsSuccess) TempData["EnterpriseErrorMessage"] = result.ErrorMessage ?? "The meter status could not be updated.";
        else TempData["EnterpriseStatusMessage"] = "Meter status updated.";
        return RedirectToAction(nameof(Meters), new { userId, search, zoneId, status = meterStatusFilter, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateEnterpriseUser([Bind(Prefix = "FormInput")] EnterpriseUserWriteFormInput input, int userId = 0, string? tab = "admins", string? search = null, string? roleFilter = null, int? zoneFilter = null, string? statusFilter = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, int? year = null, CancellationToken cancellationToken = default)
    {
        if (!ModelState.IsValid || input.UserId <= 0) { TempData["EnterpriseErrorMessage"] = "Enter a valid name and phone number."; return RedirectToAction(nameof(Users), new { userId, tab, search, role = roleFilter, zoneId = zoneFilter, status = statusFilter, sortBy, sortDir, page, pageSize, year }); }
        var current = await apiClient.GetUserDetailsAsync(input.UserId, cancellationToken);
        if (!current.IsSuccess || current.Value is null) { TempData["EnterpriseErrorMessage"] = current.ErrorMessage ?? "User details could not be loaded."; }
        else
        {
            var isAdmin = current.Value.Role is "EnterpriseAdmin" or "ZoneAdmin";
            var nextRole = isAdmin && input.Role is "EnterpriseAdmin" or "ZoneAdmin" ? input.Role : current.Value.Role;
            int? nextZone = nextRole == "ZoneAdmin" ? (input.ZoneId ?? current.Value.ZoneId) : nextRole == "Consumer" ? current.Value.ZoneId : null;
            var saved = await apiClient.UpdateUserAsync(input.UserId, new UpdateUserApiRequest(input.FullName.Trim(), input.Phone?.Trim(), isAdmin ? nextRole : null, nextZone), cancellationToken);
            if (!saved.IsSuccess) TempData["EnterpriseErrorMessage"] = saved.ValidationErrors is { Count: > 0 }
                ? string.Join(" ", saved.ValidationErrors.SelectMany(pair => pair.Value.Select(message => $"{pair.Key}: {message}")))
                : saved.ErrorMessage ?? "User changes could not be saved.";
            else TempData["EnterpriseStatusMessage"] = "User changes were saved.";
        }
        return RedirectToAction(nameof(Users), new { userId, tab, search, role = roleFilter, zoneId = zoneFilter, status = statusFilter, sortBy, sortDir, page, pageSize, year });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateEnterpriseUserStatus(int targetUserId, string status, int userId = 0, string? tab = "admins", string? search = null, string? roleFilter = null, int? zoneFilter = null, string? statusFilter = null, string? sortBy = null, string? sortDir = null, int page = 1, int pageSize = 10, int? year = null, CancellationToken cancellationToken = default)
    {
        if (status is not ("Active" or "Deactivated")) return BadRequest();
        var result = await apiClient.UpdateUserStatusAsync(targetUserId, new UpdateStatusApiRequest(status, "Changed by Enterprise Admin"), cancellationToken);
        if (!result.IsSuccess) TempData["EnterpriseErrorMessage"] = result.ErrorMessage ?? "User status could not be updated.";
        else TempData["EnterpriseStatusMessage"] = $"User status updated. {result.Value!.AffectedMeterCount} meter(s) affected.";
        return RedirectToAction(nameof(Users), new { userId, tab, search, role = roleFilter, zoneId = zoneFilter, status = statusFilter, sortBy, sortDir, page, pageSize, year });
    }

    [HttpGet("Enterprise/ZoneDetails/{id:int?}")]
    [HttpGet("Enterprise/Zones/{id:int}")]
    public async Task<IActionResult> ZoneDetails(
        int id,
        int userId = 0,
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
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "zones", cancellationToken);
        var backUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.Action(nameof(Zones), new { userId }) ?? "/Enterprise/Zones";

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

            return View(new EnterpriseZoneDetailsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                BackToZonesUrl = backUrl,
                Header = new PageHeaderViewModel("Zone Details", "Your account information could not be loaded.", "Enterprise Administration"),
            });
        }

        var safeUserId = identityResult.Value.UserId;
        if (id <= 0)
        {
            if (isPartial)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel("Zone Not Found", "A valid positive zone ID is required.")),
                    StatusCodes.Status400BadRequest);
            }

            return View(new EnterpriseZoneDetailsViewModel
            {
                Identity = identityResult.Value,
                IsNotFound = true,
                ZoneError = "A valid positive zone ID is required.",
                BackToZonesUrl = backUrl,
                Header = new PageHeaderViewModel("Zone Not Found", "The requested zone ID is invalid.", "Enterprise Administration", "Back to Zone Management", backUrl),
            });
        }

        ZoneDetailApiResponse? zone = null;
        if (!isPartial)
        {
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

            zone = zoneResult.Value;
        }

        var zoneIdValue = zone?.ZoneId ?? id;
        var zoneNameDisplay = zone?.ZoneName ?? $"Zone #{zoneIdValue}";
        var activeTab = string.Equals(tab, "users", StringComparison.OrdinalIgnoreCase)
            ? "users"
            : string.Equals(tab, "alerts", StringComparison.OrdinalIgnoreCase)
                ? "alerts"
                : "meters";
        var normalizedPage = NormalizePage(page);
        var normalizedPageSize = NormalizePageSize(pageSize);
        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        var normalizedRole = string.IsNullOrWhiteSpace(role) ? null : role.Trim();
        var resetUrl = Url.Action(nameof(ZoneDetails), new { id = zoneIdValue, userId = safeUserId, tab = activeTab, returnUrl }) ?? "#";
        var hasResetState = normalizedSearch is not null
            || normalizedStatus is not null
            || (activeTab == "users" && normalizedRole is not null)
            || normalizedPageSize != 10
            || !string.IsNullOrWhiteSpace(sortBy);

        string? adminPhone = null;
        string? adminStatus = null;
        var alertsCount = 0;
        decimal currentConsumptionKwh = 0;
        decimal previousConsumptionKwh = 0;

        if (!isPartial && zone is not null)
        {
            var adminTask = zone.AdminUserId is int adminId
                ? apiClient.GetUserDetailsAsync(adminId, cancellationToken)
                : Task.FromResult(ApiReadResult<UserDetailApiResponse>.Failure("No admin"));
            var alertsCountTask = activeTab == "alerts"
                ? Task.FromResult(ApiReadResult<PagedApiResponse<AlertListItemApiResponse>>.Failure("Deferred"))
                : apiClient.GetAlertsPagedAsync(new AlertPagedApiQuery { ZoneId = zoneIdValue, Page = 1, PageSize = 1 }, cancellationToken);
            var consumptionTask = apiClient.GetZoneComparisonReportAsync("Month", cancellationToken: cancellationToken);

            await Task.WhenAll(adminTask, alertsCountTask, consumptionTask);

            if (adminTask.Result.IsSuccess && adminTask.Result.Value is not null)
            {
                adminPhone = adminTask.Result.Value.Phone;
                adminStatus = adminTask.Result.Value.Status;
            }
            if (alertsCountTask.Result.IsSuccess && alertsCountTask.Result.Value is not null)
            {
                alertsCount = alertsCountTask.Result.Value.TotalCount;
            }
            if (consumptionTask.Result.IsSuccess && consumptionTask.Result.Value is not null)
            {
                var zoneRow = consumptionTask.Result.Value.Zones.FirstOrDefault(z => z.ZoneId == zoneIdValue);
                if (zoneRow is not null)
                {
                    currentConsumptionKwh = zoneRow.CurrentTotalKwh;
                    previousConsumptionKwh = zoneRow.PreviousTotalKwh;
                }
            }
        }

        var consumptionChangePercent = previousConsumptionKwh > 0
            ? Math.Round(((currentConsumptionKwh - previousConsumptionKwh) / previousConsumptionKwh) * 100m, 1)
            : 0m;

        var eyebrowText = zone is not null && !string.IsNullOrWhiteSpace(zone.Location)
            ? $"Zone ID: {zoneIdValue} · {zone.Location}"
            : $"Zone ID: {zoneIdValue}";
        var header = new PageHeaderViewModel(
            zoneNameDisplay,
            !string.IsNullOrWhiteSpace(zone?.Description)
                ? zone.Description
                : "Distribution zone overview and scoped resources.",
            eyebrowText);

        IReadOnlyList<StatCardViewModel> summaryCards = zone is null
            ? []
            : [
                new(
                    "Total Meters",
                    zone.MeterCount.ToString("N0", CultureInfo.InvariantCulture),
                    "Registered in this zone",
                    Icon: "gauge"),
                new(
                    "Active Meters",
                    zone.ActiveMeterCount.ToString("N0", CultureInfo.InvariantCulture),
                    "Currently operational",
                    Icon: "zap"),
                new(
                    "Consumers",
                    zone.CustomerCount.ToString("N0", CultureInfo.InvariantCulture),
                    "Registered consumer accounts",
                    Icon: "users"),
                new(
                    "Zone Alerts",
                    alertsCount.ToString("N0", CultureInfo.InvariantCulture),
                    "Alerts associated with this zone",
                    Icon: "alert-triangle"),
            ];

        var tabs = new TabsViewModel(
            "Zone details sections",
            [
                new("meters", $"Meters ({zone?.MeterCount ?? 0})", Url.Action(nameof(ZoneDetails), new { id = zoneIdValue, userId = safeUserId, tab = "meters", returnUrl }) ?? "#", activeTab == "meters"),
                new("users", $"Users ({zone?.CustomerCount ?? 0})", Url.Action(nameof(ZoneDetails), new { id = zoneIdValue, userId = safeUserId, tab = "users", returnUrl }) ?? "#", activeTab == "users"),
                new("alerts", $"Alerts ({alertsCount})", Url.Action(nameof(ZoneDetails), new { id = zoneIdValue, userId = safeUserId, tab = "alerts", returnUrl }) ?? "#", activeTab == "alerts"),
            ]);

        string? tabError = null;
        var totalCount = 0;
        DataTableViewModel activeTable;

        if (activeTab == "alerts")
        {
            var alertsResult = await apiClient.GetAlertsPagedAsync(
                new AlertPagedApiQuery
                {
                    ZoneId = zoneIdValue,
                    Search = normalizedSearch,
                    Status = normalizedStatus,
                    SortBy = sortBy,
                    SortDir = sortDir,
                    Page = normalizedPage,
                    PageSize = normalizedPageSize,
                },
                cancellationToken);

            if (!alertsResult.IsSuccess || alertsResult.Value is null)
            {
                tabError = alertsResult.ErrorMessage ?? "Unable to load alerts for this zone.";
                activeTable = new DataTableViewModel { Caption = "Zone alerts" };
            }
            else
            {
                var paged = alertsResult.Value;
                totalCount = paged.TotalCount;
                alertsCount = paged.TotalCount;

                string AlertSortUrl(string col) => Url.Action(nameof(ZoneDetails), new
                {
                    id = zoneIdValue,
                    userId = safeUserId,
                    tab = "alerts",
                    search = normalizedSearch,
                    status = normalizedStatus,
                    sortBy = col,
                    sortDir = NextSortDir(sortBy, sortDir, col),
                    page = 1,
                    pageSize = normalizedPageSize,
                    returnUrl,
                }) ?? "#";

                string AlertPageUrl(int targetPage) => Url.Action(nameof(ZoneDetails), new
                {
                    id = zoneIdValue,
                    userId = safeUserId,
                    tab = "alerts",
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
                    Caption = $"Alerts in {zoneNameDisplay}",
                    Columns =
                    [
                        new("title", "Title", Sortable: true, SortUrl: AlertSortUrl("title"), SortDirection: ActiveSortDir(sortBy, sortDir, "title")),
                        new("severity", "Severity", Sortable: true, SortUrl: AlertSortUrl("severity"), SortDirection: ActiveSortDir(sortBy, sortDir, "severity")),
                        new("status", "Status", Sortable: true, SortUrl: AlertSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
                        new("meterNumber", "Meter"),
                        new("createdAt", "Created", Sortable: true, SortUrl: AlertSortUrl("createdAt"), SortDirection: ActiveSortDir(sortBy, sortDir, "createdAt")),
                    ],
                    Rows = paged.Items.Select(a => new DataTableRowViewModel(
                        a.AlertId.ToString(CultureInfo.InvariantCulture),
                        new Dictionary<string, DataTableCellViewModel>
                        {
                            ["title"] = new(a.Title),
                            ["severity"] = new(a.Severity, a.Severity),
                            ["status"] = new(a.Status, a.Status),
                            ["meterNumber"] = new(string.IsNullOrWhiteSpace(a.MeterNumber) ? "—" : a.MeterNumber),
                            ["createdAt"] = new(a.CreatedAt.HasValue ? a.CreatedAt.Value.ToString("dd MMM yyyy, HH:mm", CultureInfo.InvariantCulture) : "—"),
                        })).ToArray(),
                    EmptyTitle = "No alerts found",
                    EmptyDescription = $"No alerts or events have been recorded for {zoneNameDisplay}.",
                    Pagination = BuildPagination(paged, AlertPageUrl),
                };
            }
        }
        else if (activeTab == "users")
        {
            var usersResult = await apiClient.GetUsersPagedAsync(
                new UserPagedApiQuery
                {
                    ZoneId = zoneIdValue,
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
                    id = zoneIdValue,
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
                    id = zoneIdValue,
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
                    Caption = $"Users in {zoneNameDisplay}",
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
                    EmptyDescription = $"No users were found in {zoneNameDisplay} for the selected criteria.",
                    Pagination = BuildPagination(paged, UserPageUrl),
                };
            }
        }
        else
        {
        var metersResult = await apiClient.GetMetersPagedAsync(
            new MeterPagedApiQuery
            {
                ZoneId = zoneIdValue,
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
                id = zoneIdValue,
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
                id = zoneIdValue,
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
                Caption = $"Meters in {zoneNameDisplay}",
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
                EmptyDescription = $"No meters were found in {zoneNameDisplay} for the selected criteria.",
                Pagination = BuildPagination(paged, MeterPageUrl),
            };
        }
        }

        var tabLabel = activeTab switch
        {
            "users" => "users",
            "alerts" => "alerts",
            _ => "meters"
        };

        if (isPartial)
        {
            if (tabError is not null)
            {
                var retryUrl = Url.Action(nameof(ZoneDetails), new
                {
                    id = zoneIdValue,
                    userId = safeUserId,
                    tab = activeTab,
                    search = normalizedSearch,
                    status = normalizedStatus,
                    role = normalizedRole,
                    sortBy,
                    sortDir,
                    page = normalizedPage,
                    pageSize = normalizedPageSize,
                    returnUrl,
                }) ?? resetUrl;

                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel(
                            $"Unable to load {tabLabel}",
                            tabError,
                            "Retry",
                            retryUrl),
                        HasActiveFilters: hasResetState,
                        ResetUrl: resetUrl));
            }

            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    activeTable,
                    BadgeText: $"{totalCount} {tabLabel}",
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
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
            Zone = zone!,
            AdminPhone = adminPhone,
            AdminStatus = adminStatus,
            AlertsCount = alertsCount,
            CurrentConsumptionKwh = currentConsumptionKwh,
            PreviousConsumptionKwh = previousConsumptionKwh,
            ConsumptionChangePercent = consumptionChangePercent,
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
            ResetUrl = resetUrl,
            StatusOptions = statusOptions,
            RoleOptions = roleOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            ActiveTable = activeTable,
        });
    }

    [HttpGet]
    public Task<IActionResult> Meters(
        int userId = 0,
        string? search = null,
        int? zoneId = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        int? detailMeterId = null,
        long? commandRequestId = null,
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
            cancellationToken,
            commandRequestId);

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

        if (formInput.MeterId is not > 0)
        {
            ModelState.AddModelError(string.Empty, "Select an existing meter to edit.");
            return await BuildMetersViewAsync(userId, search, zoneId, status, sortBy, sortDir, page, pageSize, null, formInput, new Dictionary<string, string> { ["MeterId"] = "Select an existing meter." }, true, null, cancellationToken);
        }
        var meterResult = await apiClient.GetMeterDetailsAsync(formInput.MeterId.Value, cancellationToken: cancellationToken);
        if (!meterResult.IsSuccess || meterResult.Value is null)
        {
            TempData["EnterpriseErrorMessage"] = meterResult.ErrorMessage ?? "The meter could not be loaded for editing.";
            return RedirectToAction(nameof(Meters), new { userId, search, zoneId, status, sortBy, sortDir, page, pageSize });
        }
        var meter = meterResult.Value;
        var saveResult = await apiClient.UpdateMeterAsync(meter.MeterId, new UpdateMeterApiRequest(formInput.MeterNumber.Trim(), formInput.OwnerUserId ?? meter.OwnerUserId, formInput.ZoneId ?? meter.ZoneId, formInput.Address?.Trim(), formInput.InstalledDate ?? meter.InstalledDate, formInput.TariffCategory.Trim(), formInput.LastReading ?? meter.LastReading), cancellationToken);
        if (!saveResult.IsSuccess)
        {
            var errors = saveResult.ValidationErrors?.ToDictionary(pair => pair.Key, pair => pair.Value.FirstOrDefault() ?? "Check this value.", StringComparer.OrdinalIgnoreCase)
                ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["MeterNumber"] = saveResult.ErrorMessage ?? "The meter could not be saved." };
            return await BuildMetersViewAsync(userId, search, zoneId, status, sortBy, sortDir, page, pageSize, null, formInput, errors, true, null, cancellationToken);
        }
        TempData["EnterpriseStatusMessage"] = "Meter changes were saved.";
        return RedirectToAction(nameof(Meters), new { userId, search, zoneId, status, sortBy, sortDir, page, pageSize });
    }

    [HttpGet]
    public async Task<IActionResult> Users(
        int userId = 0,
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
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "users", cancellationToken);
        var header = new PageHeaderViewModel(
            "User & Role Management",
            "Review platform administrators, zone-scoped consumers, and historical user status trends.",
            "Enterprise Administration");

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
        var resetUrl = Url.Action(nameof(Users), new { userId = safeUserId, tab = activeTab, year = selectedYear }) ?? "#";
        var hasResetState = normalizedSearch is not null
            || effectiveZoneId.HasValue
            || normalizedStatus is not null
            || (activeTab == "admins" && effectiveRole != "ZoneAdmin")
            || normalizedPageSize != 10
            || !string.IsNullOrWhiteSpace(sortBy);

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

        Task<ApiReadResult<IReadOnlyList<ZoneApiResponse>>>? zonesTask = null;
        Task<ApiReadResult<UserStatusAnalyticsApiResponse>>? analyticsTask = null;
        Task<ApiReadResult<UserDetailApiResponse>>? detailTask = null;

        if (!isPartial)
        {
            zonesTask = apiClient.GetZonesAsync(cancellationToken);
            analyticsTask = apiClient.GetUserStatusAnalyticsAsync(selectedYear, role: null, cancellationToken);
            detailTask = detailUserId is > 0
                ? apiClient.GetUserDetailsAsync(detailUserId.Value, cancellationToken)
                : null;

            var tasks = new List<Task> { zonesTask, usersTask, analyticsTask };
            if (detailTask is not null) tasks.Add(detailTask);
            await Task.WhenAll(tasks);
        }
        else
        {
            await usersTask;
        }

        var zonesResult = zonesTask?.Result;
        var usersResult = usersTask.Result;
        var analyticsResult = analyticsTask?.Result;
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
        if (zonesResult is { IsSuccess: true, Value: not null })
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

        var analytics = analyticsResult is { IsSuccess: true } ? analyticsResult.Value : null;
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

        if (isPartial && usersError is not null)
        {
            var retryUrl = Url.Action(nameof(Users), new
            {
                userId = safeUserId,
                tab = activeTab,
                role = activeTab == "admins" ? effectiveRole : null,
                search = normalizedSearch,
                zoneId = effectiveZoneId,
                status = normalizedStatus,
                sortBy,
                sortDir,
                page = normalizedPage,
                pageSize = normalizedPageSize,
                year = selectedYear,
            }) ?? resetUrl;

            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    null,
                    new ErrorStateViewModel("Users could not be loaded", usersError, "Retry", retryUrl),
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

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
                        new("Edit", "#", DialogTarget: "enterprise-user-edit-modal", Icon: "pencil", DataAttributes: new Dictionary<string, string>
                        {
                            ["user-id"] = u.UserId.ToString(CultureInfo.InvariantCulture), ["user-name"] = u.FullName,
                            ["user-phone"] = u.Phone ?? "", ["user-role"] = u.Role, ["user-zone-id"] = u.ZoneId?.ToString(CultureInfo.InvariantCulture) ?? "",
                            ["user-status"] = u.Status,
                        }),
                        new(string.Equals(u.Status, "Active", StringComparison.OrdinalIgnoreCase) ? "Deactivate" : "Activate", "#", Variant: string.Equals(u.Status, "Active", StringComparison.OrdinalIgnoreCase) ? "destructive" : null, DialogTarget: "enterprise-user-status-modal", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                        {
                            ["user-id"] = u.UserId.ToString(CultureInfo.InvariantCulture), ["user-name"] = u.FullName,
                            ["user-next-status"] = string.Equals(u.Status, "Active", StringComparison.OrdinalIgnoreCase) ? "Deactivated" : "Active",
                            ["user-next-action"] = string.Equals(u.Status, "Active", StringComparison.OrdinalIgnoreCase) ? "Deactivate" : "Activate",
                        }),
                    ]);
            }).ToArray(),
            EmptyTitle = "No users match the current filters",
            EmptyDescription = "Try adjusting the search term, role, zone, or status filter.",
            Pagination = usersResult.Value is not null ? BuildPagination(usersResult.Value, UserPageUrl) : null,
        };

        if (isPartial)
        {
            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    usersTable,
                    BadgeText: $"{totalCount} users",
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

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
            AnalyticsError = analyticsResult is { IsSuccess: true } ? null : (analyticsResult?.ErrorMessage ?? "Unable to load user status analytics."),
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
    public async Task<IActionResult> ExportZoneComparisonReport(
        string? timeRange = "Month",
        int? zoneId = null,
        string format = "csv",
        CancellationToken cancellationToken = default)
    {
        var result = await apiClient.ExportZoneComparisonReportAsync(timeRange, format: format, zoneId: zoneId, cancellationToken: cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            TempData["EnterpriseErrorMessage"] = result.ErrorMessage ?? "The Enterprise comparison report could not be exported.";
            return RedirectToAction(nameof(Reports), new { timeRange, zoneId });
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet]
    public async Task<IActionResult> Reports(
        int userId = 0,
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
                    Subtitle: $"Total consumption ({unit})",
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
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(null, "alerts", cancellationToken);
        var header = new PageHeaderViewModel(
            "Alerts",
            "Monitor alerts across all distribution zones. Alert status changes are separate from personal notification read state.",
            "Enterprise Monitoring");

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

            return View(new EnterpriseAlertsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var effectiveZoneId = zoneId is > 0 ? zoneId : null;
        var normalizedSeverity = new[] { "Critical", "Warning", "Info" }
            .FirstOrDefault(value => string.Equals(value, severity?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedStatus = new[] { "Open", "Acknowledged", "Resolved" }
            .FirstOrDefault(value => string.Equals(value, status?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = pageSize is 10 or 25 or 50 ? pageSize : 10;
        var effectiveSortBy = new[] { "alertId", "title", "zoneName", "severity", "status", "createdAt" }
            .FirstOrDefault(value => string.Equals(value, sortBy?.Trim(), StringComparison.OrdinalIgnoreCase)) ?? "createdAt";
        var effectiveSortDir = string.Equals(sortDir?.Trim(), "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
        var resetUrl = Url.Action(nameof(Alerts)) ?? "/Enterprise/Alerts";
        var hasResetState = normalizedSearch is not null
            || effectiveZoneId.HasValue
            || normalizedSeverity is not null
            || normalizedStatus is not null
            || normalizedPageSize != 10
            || !string.IsNullOrWhiteSpace(sortBy);

        Task<ApiReadResult<IReadOnlyList<ZoneApiResponse>>>? zonesTask = isPartial
            ? null
            : apiClient.GetZonesAsync(cancellationToken);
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

        if (zonesTask is not null)
        {
            await Task.WhenAll(zonesTask, alertsTask);
        }
        else
        {
            await alertsTask;
        }

        var zonesResult = zonesTask?.Result;
        var alertsResult = alertsTask.Result;

        var zoneOptions = new List<SelectOptionViewModel>
        {
            new("", "All zones", !effectiveZoneId.HasValue),
        };
        if (zonesResult is { IsSuccess: true, Value: not null })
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

        string? alertsError = alertsResult.IsSuccess && alertsResult.Value is not null
            ? null
            : alertsResult.ErrorMessage ?? "Unable to load alerts.";

        var currentPage = alertsResult.Value?.Page ?? normalizedPage;
        var totalCount = alertsResult.Value?.TotalCount ?? 0;

        if (isPartial && alertsError is not null)
        {
            var retryUrl = Url.Action(nameof(Alerts), new
            {
                search = normalizedSearch,
                zoneId = effectiveZoneId,
                severity = normalizedSeverity,
                status = normalizedStatus,
                sortBy,
                sortDir,
                page = normalizedPage,
                pageSize = normalizedPageSize,
            }) ?? resetUrl;

            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    null,
                    new ErrorStateViewModel("Alerts could not be loaded", alertsError, "Retry", retryUrl),
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

        string AlertSortUrl(string col) => Url.Action(nameof(Alerts), new
        {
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
                var dataAttributes = new Dictionary<string, string>
                {
                    ["alert-id"] = a.AlertId.ToString(CultureInfo.InvariantCulture),
                    ["alert-title"] = a.Title,
                    ["alert-description"] = descriptionDisplay,
                    ["alert-zone"] = a.ZoneName,
                    ["alert-meter"] = meterDisplay,
                    ["alert-severity"] = a.Severity,
                    ["alert-status"] = a.Status,
                    ["alert-created"] = createdIst,
                };
                var actions = new List<DataTableActionViewModel>
                {
                    new("View Details", "#", DialogTarget: "alert-details-modal", Icon: "eye", DataAttributes: new Dictionary<string, string>(dataAttributes)
                    {
                        ["alert-action"] = "details",
                    }),
                };
                if (string.Equals(a.Status, "Open", StringComparison.OrdinalIgnoreCase))
                {
                    actions.Add(new("Acknowledge", "#", DialogTarget: "alert-details-modal", Icon: "check", DataAttributes: new Dictionary<string, string>(dataAttributes)
                    {
                        ["alert-action"] = "Acknowledged",
                        ["mdms-permission"] = "alerts.acknowledge",
                    }));
                }
                if (string.Equals(a.Status, "Open", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(a.Status, "Acknowledged", StringComparison.OrdinalIgnoreCase))
                {
                    actions.Add(new("Resolve", "#", Variant: "destructive", DialogTarget: "alert-details-modal", Icon: "check", DataAttributes: new Dictionary<string, string>(dataAttributes)
                    {
                        ["alert-action"] = "Resolved",
                        ["mdms-permission"] = "alerts.resolve",
                    }));
                }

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
                    actions);
            }).ToArray(),
            EmptyTitle = "No alerts match the current filters",
            EmptyDescription = "Try clearing the search term, zone, severity, or status filter.",
            Pagination = alertsResult.Value is not null ? BuildPagination(alertsResult.Value, AlertPageUrl) : null,
        };

        if (isPartial)
        {
            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    alertsTable,
                    BadgeText: $"{totalCount} alerts",
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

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
            StatusMessage = TempData["EnterpriseAlertsStatus"] as string,
            ErrorMessage = TempData["EnterpriseAlertsError"] as string,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateEnterpriseAlertStatus(
        int alertId,
        string? targetStatus,
        string? notes = null,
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
        var normalizedTarget = string.Equals(targetStatus?.Trim(), "Acknowledged", StringComparison.OrdinalIgnoreCase)
            ? "Acknowledged"
            : string.Equals(targetStatus?.Trim(), "Resolved", StringComparison.OrdinalIgnoreCase)
                ? "Resolved"
                : string.Empty;
        var trimmedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (alertId <= 0 || (normalizedTarget != "Acknowledged" && normalizedTarget != "Resolved"))
        {
            TempData["EnterpriseAlertsError"] = "Choose a valid alert action.";
        }
        else if (trimmedNotes is { Length: > 300 })
        {
            TempData["EnterpriseAlertsError"] = "Notes cannot exceed 300 characters.";
        }
        else
        {
            var request = new UpdateAlertStatusApiRequest(normalizedTarget, trimmedNotes);
            var result = normalizedTarget == "Acknowledged"
                ? await apiClient.AcknowledgeAlertAsync(alertId, request, cancellationToken)
                : await apiClient.ResolveAlertAsync(alertId, request, cancellationToken);

            if (!result.IsSuccess || result.Value is null)
            {
                TempData["EnterpriseAlertsError"] = result.ErrorMessage ?? "Unable to update alert status.";
            }
            else
            {
                TempData["EnterpriseAlertsStatus"] = $"Alert #{result.Value.AlertId} marked as {result.Value.Status}.";
            }
        }

        return RedirectToAction(nameof(Alerts), new
        {
            search,
            zoneId,
            severity,
            status,
            sortBy,
            sortDir,
            page = Math.Max(1, page),
            pageSize = pageSize is 10 or 25 or 50 ? pageSize : 10,
        });
    }

    [HttpGet]
    public async Task<IActionResult> ExportAuditLogs(
        string? search = null,
        int? filterUserId = null,
        string? status = null,
        string? actionFilter = null,
        string? resourceFilter = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string? sortBy = null,
        string? sortDir = null,
        string format = "csv",
        CancellationToken cancellationToken = default)
    {
        var result = await apiClient.ExportAuditLogsAsync(new AuditLogPagedApiQuery
        {
            Search = search,
            UserId = filterUserId,
            Status = status,
            Action = actionFilter,
            Resource = resourceFilter,
            From = from,
            To = to,
            SortBy = sortBy,
            SortDir = sortDir,
        }, format, cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["EnterpriseErrorMessage"] = result.ErrorMessage ?? "Audit logs could not be exported.";
            return RedirectToAction(nameof(AuditLogs), new { search, filterUserId, status, actionFilter, resourceFilter, from, to, sortBy, sortDir });
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet]
    public async Task<IActionResult> AuditLogs(
        int userId = 0,
        string? search = null,
        int? filterUserId = null,
        string? status = null,
        string? actionFilter = null,
        string? resourceFilter = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "audit-logs", cancellationToken);
        var header = new PageHeaderViewModel(
            "Enterprise Audit Logs",
            "Monitor user activity, security events, and system operations across the enterprise.",
            "Enterprise");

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

            return View("AuditLogs", new EnterpriseAuditLogsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var normalizedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var effectiveFilterUserId = filterUserId is > 0 ? filterUserId : null;
        var normalizedStatus = string.IsNullOrWhiteSpace(status) ? null : status.Trim();
        var normalizedAction = string.IsNullOrWhiteSpace(actionFilter) ? null : actionFilter.Trim();
        var normalizedResource = string.IsNullOrWhiteSpace(resourceFilter) ? null : resourceFilter.Trim();
        var normalizedPage = NormalizePage(page);
        var normalizedPageSize = NormalizePageSize(pageSize);

        var allowedSorts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "timestamp", "logId", "action", "resource", "status", "userName"
        };
        var effectiveSortBy = !string.IsNullOrWhiteSpace(sortBy) && allowedSorts.Contains(sortBy.Trim())
            ? sortBy.Trim()
            : "timestamp";
        var effectiveSortDir = string.Equals(sortDir?.Trim(), "asc", StringComparison.OrdinalIgnoreCase)
            ? "asc"
            : "desc";

        var fromText = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toText = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var resetUrl = Url.Action(nameof(AuditLogs), new { userId = identityResult.Value.UserId }) ?? "#";
        var hasResetState = normalizedSearch is not null
            || effectiveFilterUserId.HasValue
            || normalizedStatus is not null
            || normalizedAction is not null
            || normalizedResource is not null
            || from.HasValue
            || to.HasValue
            || normalizedPageSize != 10
            || !string.IsNullOrWhiteSpace(sortBy);

        string? filterValidationError = null;
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            filterValidationError = "The 'From' date cannot be later than the 'To' date.";
        }

        if (isPartial)
        {
            if (filterValidationError is not null)
            {
                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel("Invalid filter parameters", filterValidationError, "Reset filters", resetUrl),
                        HasActiveFilters: hasResetState,
                        ResetUrl: resetUrl),
                    StatusCodes.Status400BadRequest);
            }

            var partialLogsResult = await apiClient.GetAuditLogsPagedAsync(
                new AuditLogPagedApiQuery
                {
                    Page = normalizedPage,
                    PageSize = normalizedPageSize,
                    Search = normalizedSearch,
                    UserId = effectiveFilterUserId,
                    Status = normalizedStatus,
                    Action = normalizedAction,
                    Resource = normalizedResource,
                    From = from,
                    To = to,
                    SortBy = effectiveSortBy,
                    SortDir = effectiveSortDir,
                },
                cancellationToken);

            if (!partialLogsResult.IsSuccess || partialLogsResult.Value is null)
            {
                var retryUrl = Url.Action(nameof(AuditLogs), new
                {
                    userId = identityResult.Value.UserId,
                    search = normalizedSearch,
                    filterUserId = effectiveFilterUserId,
                    status = normalizedStatus,
                    resourceFilter = normalizedResource,
                    actionFilter = normalizedAction,
                    from = fromText,
                    to = toText,
                    sortBy,
                    sortDir,
                    page = normalizedPage,
                    pageSize = normalizedPageSize,
                }) ?? resetUrl;

                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel(
                            "Audit logs could not be loaded",
                            partialLogsResult.ErrorMessage ?? "The backend returned no audit log data.",
                            "Retry",
                            retryUrl),
                        HasActiveFilters: hasResetState,
                        ResetUrl: resetUrl));
            }

            var partialTable = BuildAuditLogsTable(
                partialLogsResult.Value,
                identityResult.Value.UserId,
                normalizedSearch,
                effectiveFilterUserId,
                normalizedStatus,
                normalizedAction,
                normalizedResource,
                fromText,
                toText,
                effectiveSortBy,
                effectiveSortDir,
                normalizedPageSize);

            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    partialTable,
                    BadgeText: $"{partialLogsResult.Value.TotalCount} logs",
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

        var usersTask = apiClient.GetUsersAsync(cancellationToken);
        var successCountTask = apiClient.GetAuditLogsPagedAsync(new AuditLogPagedApiQuery { Status = "Success", Page = 1, PageSize = 1 }, cancellationToken);
        var rejectedCountTask = apiClient.GetAuditLogsPagedAsync(new AuditLogPagedApiQuery { Status = "Rejected", Page = 1, PageSize = 1 }, cancellationToken);
        var failedCountTask = apiClient.GetAuditLogsPagedAsync(new AuditLogPagedApiQuery { Status = "Failed", Page = 1, PageSize = 1 }, cancellationToken);
        var ignoredCountTask = apiClient.GetAuditLogsPagedAsync(new AuditLogPagedApiQuery { Status = "Ignored", Page = 1, PageSize = 1 }, cancellationToken);
        var totalSummaryTask = apiClient.GetAuditLogsPagedAsync(new AuditLogPagedApiQuery { Page = 1, PageSize = 1 }, cancellationToken);

        Task<ApiReadResult<PagedApiResponse<AuditLogListItemApiResponse>>>? logsTask = null;
        if (filterValidationError is null)
        {
            logsTask = apiClient.GetAuditLogsPagedAsync(
                new AuditLogPagedApiQuery
                {
                    Page = normalizedPage,
                    PageSize = normalizedPageSize,
                    Search = normalizedSearch,
                    UserId = effectiveFilterUserId,
                    Status = normalizedStatus,
                    Action = normalizedAction,
                    Resource = normalizedResource,
                    From = from,
                    To = to,
                    SortBy = effectiveSortBy,
                    SortDir = effectiveSortDir,
                },
                cancellationToken);

            await Task.WhenAll(usersTask, successCountTask, rejectedCountTask, failedCountTask, ignoredCountTask, totalSummaryTask, logsTask);
        }
        else
        {
            await Task.WhenAll(usersTask, successCountTask, rejectedCountTask, failedCountTask, ignoredCountTask, totalSummaryTask);
        }

        var usersResult = usersTask.Result;
        var userOptions = new List<SelectOptionViewModel>
        {
            new("", "All users", !effectiveFilterUserId.HasValue),
        };
        if (usersResult.IsSuccess && usersResult.Value is not null)
        {
            foreach (var u in usersResult.Value.OrderBy(u => u.FullName))
            {
                userOptions.Add(new SelectOptionViewModel(
                    u.UserId.ToString(CultureInfo.InvariantCulture),
                    $"{u.FullName} ({u.Role})",
                    effectiveFilterUserId == u.UserId));
            }
        }

        IReadOnlyList<SelectOptionViewModel> statusOptions =
        [
            new("", "All statuses", normalizedStatus is null),
            new("Success", "Success", string.Equals(normalizedStatus, "Success", StringComparison.OrdinalIgnoreCase)),
            new("Rejected", "Rejected", string.Equals(normalizedStatus, "Rejected", StringComparison.OrdinalIgnoreCase)),
            new("Failed", "Failed", string.Equals(normalizedStatus, "Failed", StringComparison.OrdinalIgnoreCase)),
            new("Ignored", "Ignored", string.Equals(normalizedStatus, "Ignored", StringComparison.OrdinalIgnoreCase)),
        ];

        var hasSummaryCounts = totalSummaryTask.Result.IsSuccess
            && totalSummaryTask.Result.Value is not null
            && successCountTask.Result.IsSuccess
            && successCountTask.Result.Value is not null
            && failedCountTask.Result.IsSuccess
            && failedCountTask.Result.Value is not null
            && rejectedCountTask.Result.IsSuccess
            && rejectedCountTask.Result.Value is not null
            && ignoredCountTask.Result.IsSuccess
            && ignoredCountTask.Result.Value is not null;

        IReadOnlyList<StatCardViewModel> summaryCards = [];
        IReadOnlyList<AuditStatusSummaryViewModel> statusBreakdown = [];
        if (hasSummaryCounts)
        {
            var totalAll = totalSummaryTask.Result.Value!.TotalCount;
            var successCount = successCountTask.Result.Value!.TotalCount;
            var failedCount = failedCountTask.Result.Value!.TotalCount;
            var rejectedCount = rejectedCountTask.Result.Value!.TotalCount;
            var ignoredCount = ignoredCountTask.Result.Value!.TotalCount;

            summaryCards =
            [
                new("Total Activities", totalAll.ToString("N0", CultureInfo.InvariantCulture), "Recorded audit events"),
                new("Successful", successCount.ToString("N0", CultureInfo.InvariantCulture), "Successfully completed"),
                new("Failed", failedCount.ToString("N0", CultureInfo.InvariantCulture), "Failed operations"),
                new("Rejected", rejectedCount.ToString("N0", CultureInfo.InvariantCulture), "Rejected operations"),
                new("Ignored", ignoredCount.ToString("N0", CultureInfo.InvariantCulture), "Ignored events"),
            ];

            decimal Pct(int count) => totalAll > 0 ? Math.Round(count * 100m / totalAll, 1, MidpointRounding.AwayFromZero) : 0m;
            statusBreakdown =
            [
                new("Success", successCount, Pct(successCount), "audit-tone-success"),
                new("Failed", failedCount, Pct(failedCount), "audit-tone-danger"),
                new("Rejected", rejectedCount, Pct(rejectedCount), "audit-tone-danger"),
                new("Ignored", ignoredCount, Pct(ignoredCount), "audit-tone-info"),
            ];
        }

        if (filterValidationError is not null)
        {
            return View("AuditLogs", new EnterpriseAuditLogsViewModel
            {
                Identity = identityResult.Value,
                Header = header,
                FilterValidationError = filterValidationError,
                Search = normalizedSearch,
                FilterUserId = effectiveFilterUserId,
                Status = normalizedStatus,
                ActionFilter = normalizedAction,
                Resource = normalizedResource,
                From = fromText,
                To = toText,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                ResetUrl = resetUrl,
                HasSummaryCounts = hasSummaryCounts,
                SummaryCards = summaryCards,
                StatusBreakdown = statusBreakdown,
                UserOptions = userOptions,
                StatusOptions = statusOptions,
                PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            });
        }

        var logsResult = logsTask!.Result;
        if (!logsResult.IsSuccess || logsResult.Value is null)
        {
            return View("AuditLogs", new EnterpriseAuditLogsViewModel
            {
                Identity = identityResult.Value,
                Header = header,
                AuditLogsError = logsResult.ErrorMessage ?? "The backend returned no audit log data.",
                Search = normalizedSearch,
                FilterUserId = effectiveFilterUserId,
                Status = normalizedStatus,
                ActionFilter = normalizedAction,
                Resource = normalizedResource,
                From = fromText,
                To = toText,
                SortBy = sortBy,
                SortDir = sortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                ResetUrl = resetUrl,
                HasSummaryCounts = hasSummaryCounts,
                SummaryCards = summaryCards,
                StatusBreakdown = statusBreakdown,
                UserOptions = userOptions,
                StatusOptions = statusOptions,
                PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            });
        }

        var paged = logsResult.Value;
        var table = BuildAuditLogsTable(
            paged,
            identityResult.Value.UserId,
            normalizedSearch,
            effectiveFilterUserId,
            normalizedStatus,
            normalizedAction,
            normalizedResource,
            fromText,
            toText,
            effectiveSortBy,
            effectiveSortDir,
            normalizedPageSize);

        return View("AuditLogs", new EnterpriseAuditLogsViewModel
        {
            Identity = identityResult.Value,
            Header = header,
            Search = normalizedSearch,
            FilterUserId = effectiveFilterUserId,
            Status = normalizedStatus,
            ActionFilter = normalizedAction,
            Resource = normalizedResource,
            From = fromText,
            To = toText,
            SortBy = effectiveSortBy,
            SortDir = effectiveSortDir,
            Page = paged.Page,
            PageSize = paged.PageSize,
            TotalCount = paged.TotalCount,
            ResetUrl = resetUrl,
            HasSummaryCounts = hasSummaryCounts,
            SummaryCards = summaryCards,
            StatusBreakdown = statusBreakdown,
            AuditLogsTable = table,
            UserOptions = userOptions,
            StatusOptions = statusOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
        });
    }

    private DataTableViewModel BuildAuditLogsTable(
        PagedApiResponse<AuditLogListItemApiResponse> paged,
        int identityUserId,
        string? normalizedSearch,
        int? effectiveFilterUserId,
        string? normalizedStatus,
        string? normalizedAction,
        string? normalizedResource,
        string? fromText,
        string? toText,
        string effectiveSortBy,
        string effectiveSortDir,
        int normalizedPageSize)
    {
        string AuditSortUrl(string col) => Url.Action(nameof(AuditLogs), new
        {
            userId = identityUserId,
            search = normalizedSearch,
            filterUserId = effectiveFilterUserId,
            status = normalizedStatus,
            actionFilter = normalizedAction,
            resourceFilter = normalizedResource,
            from = fromText,
            to = toText,
            sortBy = col,
            sortDir = NextSortDir(effectiveSortBy, effectiveSortDir, col),
            page = 1,
            pageSize = normalizedPageSize,
        }) ?? "#";

        string AuditPageUrl(int targetPage) => Url.Action(nameof(AuditLogs), new
        {
            userId = identityUserId,
            search = normalizedSearch,
            filterUserId = effectiveFilterUserId,
            status = normalizedStatus,
            actionFilter = normalizedAction,
            resourceFilter = normalizedResource,
            from = fromText,
            to = toText,
            sortBy = effectiveSortBy,
            sortDir = effectiveSortDir,
            page = targetPage,
            pageSize = normalizedPageSize,
        }) ?? "#";

        return new DataTableViewModel
        {
            Caption = L["Enterprise_AuditLogsHeading"].Value,
            Columns =
            [
                new("logId", L["Enterprise_LogId"].Value, true, AuditSortUrl("logId"), ActiveSortDir(effectiveSortBy, effectiveSortDir, "logId")),
                new("timestamp", L["Enterprise_Timestamp"].Value, true, AuditSortUrl("timestamp"), ActiveSortDir(effectiveSortBy, effectiveSortDir, "timestamp")),
                new("userName", L["Common_User"].Value, true, AuditSortUrl("userName"), ActiveSortDir(effectiveSortBy, effectiveSortDir, "userName")),
                new("userRole", L["Common_Role"].Value),
                new("action", L["Common_Action"].Value, true, AuditSortUrl("action"), ActiveSortDir(effectiveSortBy, effectiveSortDir, "action")),
                new("resource", L["Enterprise_Resource"].Value, true, AuditSortUrl("resource"), ActiveSortDir(effectiveSortBy, effectiveSortDir, "resource")),
                new("status", L["Common_Status"].Value, true, AuditSortUrl("status"), ActiveSortDir(effectiveSortBy, effectiveSortDir, "status")),
            ],
            Rows = paged.Items.Select(log =>
            {
                var logIdDisplay = $"#{log.LogId.ToString(CultureInfo.InvariantCulture)}";
                var timestampDisplay = FormatIstTimestamp(log.Timestamp);
                var userDisplay = !string.IsNullOrWhiteSpace(log.UserName)
                    ? log.UserName
                    : log.UserId.HasValue
                        ? L["Enterprise_UserWithId", log.UserId.Value].Value
                        : L["Enterprise_SystemActor"].Value;
                var roleDisplay = string.IsNullOrWhiteSpace(log.UserRole) ? L["Enterprise_SystemActor"].Value : log.UserRole;
                var resourceDisplay = string.IsNullOrWhiteSpace(log.Resource) ? "—" : log.Resource;
                var statusDisplay = string.IsNullOrWhiteSpace(log.Status) ? L["Common_Unknown"].Value : log.Status;

                return new DataTableRowViewModel(
                    log.LogId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["logId"] = new(logIdDisplay),
                        ["timestamp"] = new(timestampDisplay),
                        ["userName"] = new(userDisplay),
                        ["userRole"] = new(roleDisplay, roleDisplay),
                        ["action"] = new(log.Action),
                        ["resource"] = new(resourceDisplay),
                        ["status"] = new(statusDisplay, statusDisplay),
                    },
                    [
                        new(L["Meters_ViewDetails"].Value, "#", DialogTarget: "audit-log-details-modal", Icon: "eye", DataAttributes: new Dictionary<string, string>
                        {
                            ["log-id"] = logIdDisplay,
                            ["log-timestamp"] = timestampDisplay,
                            ["log-user"] = userDisplay,
                            ["log-email"] = string.IsNullOrWhiteSpace(log.UserEmail) ? "—" : log.UserEmail,
                            ["log-role"] = roleDisplay,
                            ["log-action"] = log.Action,
                            ["log-resource"] = resourceDisplay,
                            ["log-status"] = statusDisplay,
                        }),
                    ]);
            }).ToArray(),
            EmptyTitle = L["Enterprise_NoAuditLogsTitle"].Value,
            EmptyDescription = "No audit log entries match your current search or filter criteria.",
            Pagination = BuildPagination(paged, AuditPageUrl),
        };
    }

    [HttpGet]
    public Task<IActionResult> Settings(CancellationToken cancellationToken = default)
        => BuildSettingsViewAsync(null, null, null, null, TempData["EnterpriseSettingsSuccess"] as string, cancellationToken);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSettings(
        EnterpriseSettingsFormInput formInput,
        CancellationToken cancellationToken = default)
    {
        var formErrors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (!ModelState.IsValid)
        {
            foreach (var (key, entry) in ModelState)
            {
                if (entry.Errors.Count > 0)
                {
                    formErrors[key] = entry.Errors[0].ErrorMessage;
                }
            }

            return await BuildSettingsViewAsync(
                formInput,
                formErrors,
                "Please fix the highlighted validation errors.",
                null,
                null,
                cancellationToken);
        }

        var result = await apiClient.UpdateEnterpriseSettingAsync(
            new UpdateEnterpriseSettingApiRequest(
                formInput.DataRetentionPeriod,
                formInput.AutoLogoutTimer,
                formInput.AuditLogRetention,
                formInput.TimeZone.Trim(),
                formInput.DefaultLanguage.Trim(),
                formInput.Currency.Trim(),
                formInput.EmailNotifications,
                formInput.SmsNotifications),
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            if (result.ValidationErrors is { Count: > 0 })
            {
                foreach (var (key, messages) in result.ValidationErrors)
                {
                    formErrors[key.Split('.').Last()] = messages.FirstOrDefault() ?? "Check this value.";
                }
            }

            return await BuildSettingsViewAsync(
                formInput,
                formErrors,
                null,
                result.ErrorMessage ?? "Enterprise settings could not be saved.",
                null,
                cancellationToken);
        }

        TempData["EnterpriseSettingsSuccess"] = "Enterprise settings saved.";
        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveTariffSettings(string tariffMode, decimal fixedTariffRate, CancellationToken cancellationToken = default)
    {
        if (tariffMode is not ("Slab" or "Fixed") || fixedTariffRate is < 0.01m or > 1000m)
            return await BuildSettingsViewAsync(null, null, null, "Choose a supported tariff mode and a rate from 0.01 to 1,000.", null, cancellationToken);
        var result = await apiClient.UpdateEnterpriseSettingAsync(new UpdateEnterpriseSettingApiRequest(null, null, null, null, null, null, null, null, tariffMode, fixedTariffRate), cancellationToken);
        if (!result.IsSuccess)
        {
            var validation = result.ValidationErrors?.SelectMany(entry => entry.Value).ToArray() ?? [];
            var message = string.Join(" ", new[] { result.ErrorMessage, string.Join(" ", validation) }.Where(value => !string.IsNullOrWhiteSpace(value)));
            return await BuildSettingsViewAsync(null, null, null, message.Length > 0 ? message : "Tariff settings could not be saved.", null, cancellationToken);
        }
        TempData["EnterpriseSettingsSuccess"] = "Tariff settings saved. Changes apply to bills generated in the future; historical bills are unchanged.";
        return RedirectToAction(nameof(Settings));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveRolePermissions([FromForm] List<RolePermissionFormItem> permissions, CancellationToken cancellationToken = default)
    {
        var current = await apiClient.GetRolePermissionMatrixAsync(cancellationToken);
        if (!current.IsSuccess || current.Value is null)
            return await BuildSettingsViewAsync(null, null, null, current.ErrorMessage ?? "Permissions could not be loaded.", null, cancellationToken);
        var allowed = current.Value.Permissions.Where(item => item.IsEditable).ToDictionary(item => $"{item.RoleName}:{item.PermissionKey}", StringComparer.Ordinal);
        var updates = permissions.Where(item => allowed.TryGetValue($"{item.RoleName}:{item.PermissionKey}", out var existing) && existing.IsGranted != item.IsGranted)
            .Select(item => new UpdateRolePermissionItemApiRequest(item.RoleName, item.PermissionKey, item.IsGranted)).ToArray();
        if (updates.Length == 0) { TempData["EnterpriseSettingsSuccess"] = "No permission changes to save."; return RedirectToAction(nameof(Settings)); }
        var result = await apiClient.UpdateRolePermissionMatrixAsync(new UpdateRolePermissionsApiRequest(updates), cancellationToken);
        if (!result.IsSuccess)
        {
            var validation = result.ValidationErrors?.SelectMany(entry => entry.Value).ToArray() ?? [];
            var message = string.Join(" ", new[] { result.ErrorMessage, string.Join(" ", validation) }.Where(value => !string.IsNullOrWhiteSpace(value)));
            return await BuildSettingsViewAsync(null, null, null, message.Length > 0 ? message : "Permissions could not be saved.", null, cancellationToken);
        }
        TempData["EnterpriseSettingsSuccess"] = "Role permissions saved.";
        return RedirectToAction(nameof(Settings));
    }

    private async Task<IActionResult> BuildSettingsViewAsync(
        EnterpriseSettingsFormInput? postedInput,
        IReadOnlyDictionary<string, string>? formErrors,
        string? validationErrorSummary,
        string? saveErrorMessage,
        string? successMessage,
        CancellationToken cancellationToken)
    {
        var identityResult = await LoadIdentityAsync(null, "settings", cancellationToken);
        var header = new PageHeaderViewModel(
            "Enterprise Settings",
            "Configure organization-wide retention, policies, localisation, and notification defaults.",
            "Enterprise");

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            return View("Settings", new EnterpriseSettingsViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? "The backend returned no identity.",
                Header = header,
            });
        }

        var resetUrl = Url.Action(nameof(Settings)) ?? "#";
        var savedSettingsResult = await apiClient.GetCurrentEnterpriseSettingAsync(cancellationToken);
        var permissionResult = await apiClient.GetRolePermissionMatrixAsync(cancellationToken);

        EnterpriseSettingsFormInput input;
        if (postedInput is not null)
        {
            input = postedInput;
        }
        else
        {
            var settingsResult = await apiClient.GetCurrentEnterpriseSettingAsync(cancellationToken);
            if (!settingsResult.IsSuccess || settingsResult.Value is null)
            {
                return View("Settings", new EnterpriseSettingsViewModel
                {
                    Identity = identityResult.Value,
                    Header = header,
                    SettingsError = settingsResult.ErrorMessage ?? "The backend returned no enterprise settings.",
                    ResetUrl = resetUrl,
                });
            }

            var current = settingsResult.Value;

            input = new EnterpriseSettingsFormInput
            {
                SettingId = current.SettingId,
                DataRetentionPeriod = current.DataRetentionPeriod,
                AutoLogoutTimer = current.AutoLogoutTimer,
                AuditLogRetention = current.AuditLogRetention,
                TimeZone = current.TimeZone ?? string.Empty,
                DefaultLanguage = current.DefaultLanguage ?? string.Empty,
                Currency = current.Currency ?? string.Empty,
                EmailNotifications = current.EmailNotifications ?? false,
                SmsNotifications = current.SmsNotifications ?? false,
            };
        }

        IReadOnlyList<StatCardViewModel> summaryCards =
        [
            new("Data Retention", input.DataRetentionPeriod.HasValue ? $"{input.DataRetentionPeriod.Value.ToString("N0", CultureInfo.InvariantCulture)} days" : "—", "Meter telemetry retention", Icon: "activity"),
            new("Auto Logout", input.AutoLogoutTimer.HasValue ? $"{input.AutoLogoutTimer.Value.ToString("N0", CultureInfo.InvariantCulture)} min" : "—", "Session inactivity timeout", Icon: "settings"),
            new("Audit Log Retention", input.AuditLogRetention.HasValue ? $"{input.AuditLogRetention.Value.ToString("N0", CultureInfo.InvariantCulture)} days" : "—", "Security & activity history", Icon: "shield"),
        ];

        var timeZones = new List<(string Value, string Label)>
        {
            ("Asia/Kolkata", "Asia/Kolkata (India)"),
            ("UTC", "UTC"),
            ("Asia/Dubai", "Asia/Dubai"),
            ("Europe/London", "Europe/London"),
            ("America/New_York", "America/New_York"),
            ("Asia/Singapore", "Asia/Singapore"),
        };
        if (!string.IsNullOrWhiteSpace(input.TimeZone) && !timeZones.Any(t => string.Equals(t.Value, input.TimeZone, StringComparison.OrdinalIgnoreCase)))
        {
            timeZones.Add((input.TimeZone, input.TimeZone));
        }

        var languages = new List<(string Value, string Label)>
        {
            ("English", "English"),
            ("Hindi", "Hindi"),
            ("Kannada", "Kannada"),
            ("Tamil", "Tamil"),
            ("Telugu", "Telugu"),
        };
        if (!string.IsNullOrWhiteSpace(input.DefaultLanguage) && !languages.Any(l => string.Equals(l.Value, input.DefaultLanguage, StringComparison.OrdinalIgnoreCase)))
        {
            languages.Add((input.DefaultLanguage, input.DefaultLanguage));
        }

        var currencies = new List<(string Value, string Label)>
        {
            ("INR", "INR - Indian Rupee"),
            ("USD", "USD - US Dollar"),
            ("EUR", "EUR - Euro"),
            ("GBP", "GBP - British Pound"),
            ("AED", "AED - UAE Dirham"),
        };
        if (!string.IsNullOrWhiteSpace(input.Currency) && !currencies.Any(c => string.Equals(c.Value, input.Currency, StringComparison.OrdinalIgnoreCase)))
        {
            currencies.Add((input.Currency, input.Currency));
        }

        return View("Settings", new EnterpriseSettingsViewModel
        {
            Identity = identityResult.Value,
            Header = header,
            SummaryCards = summaryCards,
            FormInput = input,
            TariffMode = savedSettingsResult.Value?.TariffMode ?? "Slab",
            FixedTariffRate = savedSettingsResult.Value?.FixedTariffRate ?? 5m,
            LastRetentionRunAtUtc = savedSettingsResult.Value?.LastRetentionRunAtUtc,
            LastRetentionSummary = savedSettingsResult.Value?.LastRetentionSummary,
            PermissionMatrix = permissionResult.IsSuccess ? permissionResult.Value : null,
            PermissionError = permissionResult.IsSuccess ? null : permissionResult.ErrorMessage,
            FormErrors = formErrors ?? new Dictionary<string, string>(),
            ValidationErrorSummary = validationErrorSummary,
            SaveErrorMessage = saveErrorMessage,
            SuccessMessage = successMessage,
            ResetUrl = resetUrl,
            TimeZoneOptions = timeZones.Select(t => new SelectOptionViewModel(t.Value, t.Label, string.Equals(input.TimeZone, t.Value, StringComparison.OrdinalIgnoreCase))).ToArray(),
            LanguageOptions = languages.Select(l => new SelectOptionViewModel(l.Value, l.Label, string.Equals(input.DefaultLanguage, l.Value, StringComparison.OrdinalIgnoreCase))).ToArray(),
            CurrencyOptions = currencies.Select(c => new SelectOptionViewModel(c.Value, c.Label, string.Equals(input.Currency, c.Value, StringComparison.OrdinalIgnoreCase))).ToArray(),
        });
    }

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
        CancellationToken cancellationToken,
        long? commandRequestId = null)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "meters", cancellationToken);
        var header = new PageHeaderViewModel(
            "Meter Management",
            "Monitor smart meters across all distribution zones and review zone-level electricity consumption.",
            "Enterprise Administration");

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

        Task<ApiReadResult<IReadOnlyList<ZoneApiResponse>>>? zonesTask = null;
        Task<ApiReadResult<PagedApiResponse<UserListItemApiResponse>>>? consumersTask = null;
        Task<ApiReadResult<ZoneComparisonReportApiResponse>>? reportTask = null;
        Task<ApiReadResult<MeterDetailApiResponse>>? detailTask = null;

        if (!isPartial)
        {
            zonesTask = apiClient.GetZonesAsync(cancellationToken);
            consumersTask = apiClient.GetUsersPagedAsync(new UserPagedApiQuery { Role = "Consumer", Status = "Active", Page = 1, PageSize = 100, SortBy = "fullName", SortDir = "asc" }, cancellationToken);
            reportTask = apiClient.GetZoneComparisonReportAsync("Month", cancellationToken: cancellationToken);
            detailTask = detailMeterId is > 0
                ? apiClient.GetMeterDetailsAsync(detailMeterId.Value, cancellationToken: cancellationToken)
                : null;

            var tasks = new List<Task> { zonesTask, metersTask, reportTask };
            tasks.Add(consumersTask);
            if (detailTask is not null) tasks.Add(detailTask);
            await Task.WhenAll(tasks);
        }
        else
        {
            await metersTask;
        }

        var zonesResult = zonesTask?.Result;
        var consumersResult = consumersTask?.Result;
        var metersResult = metersTask.Result;
        var reportResult = reportTask?.Result;
        var detailResult = detailTask?.Result;

        var zoneOptions = new List<SelectOptionViewModel>
        {
            new("", "All zones", !effectiveZoneId.HasValue),
        };
        if (zonesResult is { IsSuccess: true, Value: not null })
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
        var report = reportResult is { IsSuccess: true } ? reportResult.Value : null;
        var hasConsumptionData = report is not null && report.HasData && report.Zones.Any(z => z.HasData);
        if (hasConsumptionData && report is not null)
        {
            var labels = report.Zones.Select(z => z.ZoneName).ToArray();
            var values = report.Zones.Select(z => z.HasData ? z.CurrentTotalKwh : 0m).ToArray();
            consumptionChart = new ChartCardViewModel(
                CanvasId: "enterprise-meters-zone-consumption-chart",
                Title: L["Enterprise_ConsumptionByZone"].Value,
                Subtitle: $"{report.From.ToString("dd MMM", CultureInfo.CurrentCulture)} – {report.To.ToString("dd MMM yyyy", CultureInfo.CurrentCulture)} · {L["Enterprise_OrganizationTotal", report.TotalCurrentKwh.ToString("N2", CultureInfo.CurrentCulture), report.Unit].Value}",
                AccessibleDescription: L["Enterprise_ConsumptionByZone"].Value,
                Chart: new ChartConfigViewModel(
                    Type: "bar",
                    Labels: labels,
                    Datasets:
                    [
                        new ChartDatasetViewModel(L["Enterprise_TotalConsumptionSeries", report.Unit].Value, values, ColorIndex: 0)
                    ],
                    Unit: report.Unit,
                    ShowLegend: false));
        }

        var resetUrl = Url.Action(nameof(Meters), new { userId = safeUserId }) ?? "/Enterprise/Meters";
        var hasResetState = normalizedSearch is not null
            || effectiveZoneId.HasValue
            || normalizedStatus is not null
            || normalizedPageSize != 10
            || !string.IsNullOrWhiteSpace(sortBy);
        string? metersError = metersResult.IsSuccess && metersResult.Value is not null
            ? null
            : metersResult.ErrorMessage ?? "Unable to load meters.";

        var currentPage = metersResult.Value?.Page ?? normalizedPage;
        var totalCount = metersResult.Value?.TotalCount ?? 0;

        if (isPartial && metersError is not null)
        {
            var retryUrl = Url.Action(nameof(Meters), new
            {
                userId = safeUserId,
                search = normalizedSearch,
                zoneId = effectiveZoneId,
                status = normalizedStatus,
                sortBy,
                sortDir,
                page = normalizedPage,
                pageSize = normalizedPageSize,
            }) ?? resetUrl;

            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    null,
                    new ErrorStateViewModel("Meters could not be loaded", metersError, "Retry", retryUrl),
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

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
            Selectable = true,
            Caption = L["Enterprise_MeterInventoryHeading"].Value,
            Columns =
            [
                new("meterNumber", L["Enterprise_MeterNumber"].Value, Sortable: true, SortUrl: MeterSortUrl("meterNumber"), SortDirection: ActiveSortDir(sortBy, sortDir, "meterNumber")),
                new("ownerName", L["Meters_Owner"].Value, Sortable: true, SortUrl: MeterSortUrl("ownerName"), SortDirection: ActiveSortDir(sortBy, sortDir, "ownerName")),
                new("zoneName", L["Common_Zone"].Value, Sortable: true, SortUrl: MeterSortUrl("zoneName"), SortDirection: ActiveSortDir(sortBy, sortDir, "zoneName")),
                new("status", L["Common_Status"].Value, Sortable: true, SortUrl: MeterSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
                new("lastReading", L["Meters_LastReading"].Value, Sortable: true, SortUrl: MeterSortUrl("lastReading"), SortDirection: ActiveSortDir(sortBy, sortDir, "lastReading")),
            ],
            Rows = (metersResult.Value?.Items ?? []).Select(m =>
            {
                var isActive = string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase);
                var toggleLabel = isActive ? L["Common_Deactivate"].Value : L["Common_Activate"].Value;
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
                            ["meter-owner-id"] = m.OwnerUserId.ToString(CultureInfo.InvariantCulture),
                            ["meter-zone-id"] = m.ZoneId.ToString(CultureInfo.InvariantCulture),
                            ["meter-installed-date"] = m.InstalledDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "",
                            ["meter-last-reading"] = m.LastReading?.ToString(CultureInfo.InvariantCulture) ?? "",
                        }),
                        new(toggleLabel, "#", Variant: isActive ? "destructive" : null, DialogTarget: "meter-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                        {
                            ["meter-toggle-number"] = m.MeterNumber,
                            ["meter-toggle-action"] = toggleLabel,
                            ["meter-toggle-id"] = m.MeterId.ToString(CultureInfo.InvariantCulture),
                            ["meter-toggle-status"] = isActive ? "Deactivated" : "Active",
                        }),
                    ]);
            }).ToArray(),
            EmptyTitle = "No meters match the current filters",
            EmptyDescription = "Try clearing the search term, zone, or status filter.",
            Pagination = metersResult.Value is not null ? BuildPagination(metersResult.Value, MeterPageUrl) : null,
        };

        if (isPartial)
        {
            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    metersTable,
                    BadgeText: $"{totalCount} meters",
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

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

        var commandHistoryTask = apiClient.GetBulkMeterCommandsPagedAsync(
            new BulkMeterCommandPagedApiQuery { Page = 1, PageSize = 10, SortBy = "createdAtUtc", SortDir = "desc" },
            cancellationToken);
        var commandSummaryResult = commandRequestId is > 0
            ? await apiClient.GetBulkMeterCommandSummaryAsync(commandRequestId.Value, cancellationToken)
            : null;
        var commandResultsTask = commandRequestId is > 0
            ? apiClient.GetMeterCommandsPagedAsync(
                commandRequestId.Value,
                new MeterCommandPagedApiQuery { Page = 1, PageSize = 100, SortBy = "meterNumber", SortDir = "asc" },
                cancellationToken)
            : Task.FromResult<ApiReadResult<PagedApiResponse<MeterCommandApiResponse>>?>(null);
        var commandHistoryResult = await commandHistoryTask;
        var selectedCommandResults = await commandResultsTask;
        return View("Meters", new EnterpriseMetersViewModel
        {
            Identity = identityResult.Value,
            MetersError = metersError,
            ChartError = reportResult is { IsSuccess: true } ? null : (reportResult?.ErrorMessage ?? "Unable to load consumption chart."),
            CommandSummary = commandSummaryResult is { IsSuccess: true } ? commandSummaryResult.Value : null,
            CommandHistory = commandHistoryResult is { IsSuccess: true, Value: not null } ? commandHistoryResult.Value : null,
            CommandHistoryError = commandHistoryResult is { IsSuccess: false } ? commandHistoryResult.ErrorMessage : null,
            SelectedCommand = commandSummaryResult is { IsSuccess: true } ? commandSummaryResult.Value : null,
            SelectedCommandResults = selectedCommandResults is { IsSuccess: true, Value: not null } ? selectedCommandResults.Value.Items : [],
            CommandRequestId = commandRequestId,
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
            ConsumerOptions = (consumersResult?.Value?.Items ?? []).Select(user => new EnterpriseMeterOwnerOption(user.UserId, user.FullName, user.ZoneId)).ToArray(),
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
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = await LoadIdentityAsync(userId, "zones", cancellationToken);
        var header = new PageHeaderViewModel(
            "Zone Management",
            "Manage distribution zones, assigned zone admins, and meter coverage.",
            "Enterprise Administration",
            ActionLabel: "Add Zone",
            ActionDialogTarget: "zone-form-modal");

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
        var resetUrl = Url.Action(nameof(Zones), new { userId = safeUserId }) ?? "/Enterprise/Zones";
        var hasResetState = normalizedSearch is not null
            || normalizedStatus is not null
            || normalizedPageSize != 10
            || !string.IsNullOrWhiteSpace(sortBy);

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

        Task<ApiReadResult<PagedApiResponse<UserListItemApiResponse>>>? adminsTask = isPartial
            ? null
            : apiClient.GetUsersPagedAsync(
                new UserPagedApiQuery
                {
                    Role = "ZoneAdmin",
                    Page = 1,
                    PageSize = 100,
                    SortBy = "fullName",
                    SortDir = "asc",
                },
                cancellationToken);
        Task<ApiReadResult<EnterpriseMapSummaryApiResponse>>? mapTask = isPartial ? null : apiClient.GetEnterpriseMapSummaryAsync(cancellationToken);

        if (adminsTask is not null)
        {
            await Task.WhenAll(zonesTask, adminsTask, mapTask!);
        }
        else
        {
            await zonesTask;
        }
        var zonesResult = zonesTask.Result;
        var adminsResult = adminsTask?.Result;
        var mapResult = mapTask?.Result;

        var selectedAdminId = formInput?.AdminUserId;
        var adminOptions = new List<ZoneAdminOptionViewModel>();
        if (adminsResult is { IsSuccess: true, Value: not null })
        {
            foreach (var admin in adminsResult.Value.Items.Where(admin => string.Equals(admin.Status, "Active", StringComparison.OrdinalIgnoreCase)))
            {
                adminOptions.Add(new ZoneAdminOptionViewModel(admin.UserId, admin.FullName, admin.ZoneName, admin.ZoneId, selectedAdminId == admin.UserId));
            }
        }

        var statusOptions = new List<SelectOptionViewModel>
        {
            new("", "All statuses", string.IsNullOrWhiteSpace(normalizedStatus)),
            new("Active", "Active", string.Equals(normalizedStatus, "Active", StringComparison.OrdinalIgnoreCase)),
            new("Deactivated", "Deactivated", string.Equals(normalizedStatus, "Deactivated", StringComparison.OrdinalIgnoreCase)),
        };

        if (!zonesResult.IsSuccess || zonesResult.Value is null)
        {
            if (isPartial)
            {
                var retryUrl = Url.Action(nameof(Zones), new
                {
                    userId = safeUserId,
                    search = normalizedSearch,
                    status = normalizedStatus,
                    sortBy,
                    sortDir,
                    page = normalizedPage,
                    pageSize = normalizedPageSize,
                }) ?? resetUrl;

                return AsyncTablePartial(
                    new AsyncTableRegionViewModel(
                        null,
                        new ErrorStateViewModel(
                            "Zones could not be loaded",
                            zonesResult.ErrorMessage ?? "Unable to load zones.",
                            "Retry",
                            retryUrl),
                        HasActiveFilters: hasResetState,
                        ResetUrl: resetUrl));
            }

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
            Caption = L["Enterprise_DistributionZonesHeading"].Value,
            Columns =
            [
                new("zoneId", L["Enterprise_IdColumn"].Value, Sortable: true, SortUrl: ZoneSortUrl("zoneId"), SortDirection: ActiveSortDir(sortBy, sortDir, "zoneId")),
                new("zoneName", L["Enterprise_ZoneNameLabel"].Value, Sortable: true, SortUrl: ZoneSortUrl("zoneName"), SortDirection: ActiveSortDir(sortBy, sortDir, "zoneName")),
                new("adminName", L["Enterprise_ZoneAdminTitle"].Value),
                new("meterCount", L["EndUser_MetersLabel"].Value, Sortable: true, SortUrl: ZoneSortUrl("meterCount"), SortDirection: ActiveSortDir(sortBy, sortDir, "meterCount")),
                new("customerCount", L["Enterprise_CustomersColumn"].Value, Sortable: true, SortUrl: ZoneSortUrl("customerCount"), SortDirection: ActiveSortDir(sortBy, sortDir, "customerCount")),
                new("status", L["Common_Status"].Value, Sortable: true, SortUrl: ZoneSortUrl("status"), SortDirection: ActiveSortDir(sortBy, sortDir, "status")),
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
                            ["zone-latitude"] = mapResult?.Value?.Zones.FirstOrDefault(item => item.ZoneId == z.ZoneId)?.Latitude?.ToString(CultureInfo.InvariantCulture) ?? "",
                            ["zone-longitude"] = mapResult?.Value?.Zones.FirstOrDefault(item => item.ZoneId == z.ZoneId)?.Longitude?.ToString(CultureInfo.InvariantCulture) ?? "",
                        }),
                        new(toggleLabel, "#", Variant: isActive ? "destructive" : null, DialogTarget: "zone-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                        {
                            ["zone-toggle-name"] = z.ZoneName,
                            ["zone-toggle-action"] = toggleLabel,
                            ["zone-toggle-id"] = z.ZoneId.ToString(CultureInfo.InvariantCulture),
                            ["zone-toggle-status"] = isActive ? "Deactivated" : "Active",
                            ["zone-active-meters"] = z.ActiveMeterCount.ToString(CultureInfo.InvariantCulture),
                        }),
                    ]);
            }).ToArray(),
            EmptyTitle = "No zones match the current filters",
            EmptyDescription = "Try clearing the search term or status filter.",
            Pagination = BuildPagination(paged, ZonePageUrl),
        };

        if (isPartial)
        {
            return AsyncTablePartial(
                new AsyncTableRegionViewModel(
                    table,
                    BadgeText: $"{paged.TotalCount} zones",
                    HasActiveFilters: hasResetState,
                    ResetUrl: resetUrl));
        }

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

    private IReadOnlyList<SelectOptionViewModel> BuildPageSizeOptions(int selected) =>
    [
        new("10", L["Common_PerPage", 10].Value, selected == 10),
        new("25", L["Common_PerPage", 25].Value, selected == 25),
        new("50", L["Common_PerPage", 50].Value, selected == 50),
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

        var currentPage = Math.Clamp(paged.Page, 1, paged.TotalPages);
        var startPage = paged.TotalPages <= 7 ? 1 : Math.Max(1, Math.Min(currentPage - 2, paged.TotalPages - 4));
        var endPage = paged.TotalPages <= 7 ? paged.TotalPages : Math.Min(paged.TotalPages, startPage + 4);
        var links = new List<PaginationLinkViewModel>();
        if (startPage > 1) links.Add(new PaginationLinkViewModel(1, pageUrlBuilder(1), currentPage == 1));
        if (startPage > 2) links.Add(new PaginationLinkViewModel(0, string.Empty, IsEllipsis: true));
        for (var page = startPage; page <= endPage; page++)
            links.Add(new PaginationLinkViewModel(page, pageUrlBuilder(page), page == currentPage));
        if (endPage < paged.TotalPages - 1) links.Add(new PaginationLinkViewModel(0, string.Empty, IsEllipsis: true));
        if (endPage < paged.TotalPages) links.Add(new PaginationLinkViewModel(paged.TotalPages, pageUrlBuilder(paged.TotalPages), currentPage == paged.TotalPages));

        return new PaginationViewModel(
            currentPage,
            paged.PageSize,
            paged.TotalCount,
            links,
            currentPage > 1 ? pageUrlBuilder(currentPage - 1) : null,
            currentPage < paged.TotalPages ? pageUrlBuilder(currentPage + 1) : null);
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

    private string FormatIstTimestamp(DateTime? utcTimestamp)
    {
        if (utcTimestamp is null)
        {
            return "—";
        }

        var utc = utcTimestamp.Value.Kind == DateTimeKind.Utc ? utcTimestamp.Value : DateTime.SpecifyKind(utcTimestamp.Value, DateTimeKind.Utc);
        return enterpriseFormatting.FormatDateTime(utc);
    }
}
