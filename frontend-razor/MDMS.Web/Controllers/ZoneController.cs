using System.Globalization;
using System.Text.Json;
using MDMS.Web;
using MDMS.Web.Helpers;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;

namespace MDMS.Web.Controllers;

[Authorize(Policy = MdmsPolicies.ZoneAdminOnly)]
public sealed class ZoneController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor,
    IStringLocalizer<SharedResource> L) : Controller
{
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();
    private const string AsyncTablePartialHeader = "X-MDMS-Table-Partial";
    private const string ChartPartialHeader = "X-MDMS-Chart-Partial";
    private static readonly string[] DashboardRanges = ["Day", "Week", "Month", "Year"];
    private static readonly string[] MeterDetailRanges = ["Day", "Week", "Month", "Year"];
    private static readonly string[] AllowedStatuses = ["Active", "Pending", "Deactivated"];
    private static readonly string[] AllowedTariffs = ["Residential", "Commercial", "Industrial"];
    private static readonly int[] AllowedPageSizes = [10, 25, 50];
    private static readonly JsonSerializerOptions ImportJsonOptions = new(JsonSerializerDefaults.Web);
    private const long MaxCsvUploadBytes = 2 * 1024 * 1024;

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
        var isChartPartial = string.Equals(Request.Headers[ChartPartialHeader], "1", StringComparison.Ordinal);
        var identityResult = LoadIdentity("dashboard");
        var selectedRange = NormalizeRange(range, DashboardRanges, "Week");
        var header = new PageHeaderViewModel(
            L["Pages_ZoneDashboard"].Value,
            L["Zone_DashboardSubtitle"].Value,
            L["Role_ZoneAdminSubtitle"].Value);

        if (!identityResult.IsSuccess || identityResult.Value is null)
        {
            if (isChartPartial)
            {
                return Json(new { hasData = false, error = identityResult.ErrorMessage ?? L["Common_IdentityNotReturned"].Value });
            }

            return View(new ZoneDashboardViewModel
            {
                IdentityError = identityResult.ErrorMessage ?? L["Common_IdentityNotReturned"].Value,
                Header = header,
                SelectedRange = selectedRange,
            });
        }

        var identity = identityResult.Value;
        if (identity.ZoneId is not int zoneId)
        {
            var zoneErr = L["Zone_NoZoneAssignedError"].Value;
            if (isChartPartial)
            {
                return Json(new { hasData = false, error = zoneErr });
            }

            return View(new ZoneDashboardViewModel
            {
                Identity = identity,
                DashboardError = zoneErr,
                Header = header,
                SelectedRange = selectedRange,
            });
        }

        if (isChartPartial)
        {
            Response.Headers.Append("Vary", ChartPartialHeader);
            Response.Headers.CacheControl = "no-store";
            var partialSeriesResult = await apiClient.GetConsumptionAnalyticsAsync(
                "zone",
                scopeId: zoneId,
                timeRange: selectedRange,
                cancellationToken: cancellationToken);

            if (!partialSeriesResult.IsSuccess || partialSeriesResult.Value is null)
            {
                return Json(new
                {
                    hasData = false,
                    subtitle = BuildZoneDashboardRangeSubtitle(selectedRange, "kWh"),
                    error = partialSeriesResult.ErrorMessage ?? L["Zone_SeriesLoadError"].Value,
                });
            }

            var partialPoints = partialSeriesResult.Value.Points ?? [];
            var partialHasData = partialSeriesResult.Value.HasData && partialPoints.Any(p => p.CurrentKwh > 0 || p.PreviousKwh > 0);
            var partialChart = partialHasData ? BuildAnalyticsChartConfig(partialSeriesResult.Value, partialPoints) : null;
            return Json(new
            {
                hasData = partialHasData,
                subtitle = BuildZoneDashboardRangeSubtitle(selectedRange, partialSeriesResult.Value.Unit),
                error = (string?)null,
                chart = partialChart,
            });
        }

        var dashboardTask = apiClient.GetZoneDashboardAsync(zoneId, cancellationToken);
        var seriesTask = apiClient.GetConsumptionAnalyticsAsync(
            "zone",
            scopeId: zoneId,
            timeRange: selectedRange,
            cancellationToken: cancellationToken);

        await Task.WhenAll(dashboardTask, seriesTask);

        var dashboardResult = dashboardTask.Result;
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

        var culture = CultureInfo.CurrentCulture;
        var d = dashboardResult.Value;
        var zoneHeader = new PageHeaderViewModel(
            L["Pages_ZoneDashboard"].Value,
            L["Zone_DashboardSubtitle"].Value,
            string.IsNullOrWhiteSpace(d.Location) ? L["EndUser_ZoneNamed", d.ZoneName].Value : $"{L["EndUser_ZoneNamed", d.ZoneName].Value} · {d.Location}");

        var metersUrl = Url.Action(nameof(Meters)) ?? "#";
        var alertsUrl = Url.Action(nameof(Alerts)) ?? "#";
        var addMeterUrl = Url.Action(nameof(Meters), new { openAdd = true }) ?? metersUrl;
        var generateReportUrl = Url.Action(nameof(Reports)) ?? "#";

        var usageValue = d.HasConsumptionData
            ? L["Zone_UsagePerMeterValue", d.CurrentAvgPerMeterKwh.ToString("N1", culture), d.Unit].Value
            : "—";
        var usageHint = BuildUsageHint(d);

        var kpiCards = new List<StatCardViewModel>
        {
            new(
                L["Zone_ActiveMeters"].Value,
                d.ActiveMeters.ToString("N0", culture),
                L["Zone_ActiveMetersCaption", d.TotalMeters.ToString("N0", culture), d.DeactivatedMeters.ToString("N0", culture)].Value,
                metersUrl,
                Icon: "gauge"),
            new(
                L["Zone_AverageUsage"].Value,
                usageValue,
                usageHint,
                Icon: "zap"),
            new(
                L["Zone_PendingAlerts"].Value,
                d.PendingAlerts.ToString("N0", culture),
                L["Zone_PendingAlertsCaption", d.OpenAlerts.ToString("N0", culture), d.AcknowledgedAlerts.ToString("N0", culture)].Value,
                alertsUrl,
                Icon: "alert-triangle",
                Tone: d.OpenAlerts > 0 ? "alert" : null),
        };

        var seriesResult = seriesTask.Result;
        ChartCardViewModel? activeChart = null;
        string? chartError = null;
        var hasChartData = false;

        if (!seriesResult.IsSuccess || seriesResult.Value is null)
        {
            chartError = seriesResult.ErrorMessage ?? L["Zone_SeriesLoadError"].Value;
        }
        else
        {
            var points = seriesResult.Value.Points ?? [];
            var chartSubtitle = BuildZoneDashboardRangeSubtitle(selectedRange, seriesResult.Value.Unit);
            hasChartData = seriesResult.Value.HasData && points.Any(p => p.CurrentKwh > 0 || p.PreviousKwh > 0);
            activeChart = new ChartCardViewModel(
                "zone-dashboard-consumption-chart",
                L["Zone_ConsumptionHeading"].Value,
                chartSubtitle,
                L["Zone_ChartAria"].Value,
                new TimeRangeToggleViewModel("zone-dashboard-range", selectedRange, DashboardRanges),
                hasChartData ? BuildAnalyticsChartConfig(seriesResult.Value, points) : null);
        }

        return View(new ZoneDashboardViewModel
        {
            Identity = identity,
            Header = zoneHeader,
            KpiCards = kpiCards,
            SelectedRange = selectedRange,
            ActiveChart = activeChart,
            HasChartData = hasChartData,
            ChartError = chartError,
            LastSyncedAt = d.LatestReadingAt.HasValue ? FormatIstTimestamp(d.LatestReadingAt.Value) : null,
            AddMeterUrl = addMeterUrl,
            GenerateReportUrl = generateReportUrl,
        });
    }

    [HttpGet]
    public async Task<IActionResult> Meters(
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        bool openAdd = false,
        long? commandRequestId = null,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = LoadIdentity("meters");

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
                            "Sign in",
                            Url.Action("Login", "Account"))),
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

        var bulkResultJson = isPartial ? null : TempData["ZoneMetersBulkResult"] as string;
        BulkMeterDeactivationApiResponse? bulkResult = null;
        if (!string.IsNullOrWhiteSpace(bulkResultJson))
        {
            try
            {
                bulkResult = JsonSerializer.Deserialize<BulkMeterDeactivationApiResponse>(bulkResultJson, ImportJsonOptions);
            }
            catch (JsonException)
            {
                bulkResult = null;
            }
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
            formInput: new ZoneMeterPreviewFormInput { InstalledDate = DateOnly.FromDateTime(DateTime.Today), Status = "Active", LastReading = 0m },
            formErrors: new Dictionary<string, string>(),
            formErrorMessage: null,
            statusMessage: isPartial ? null : TempData["ZoneMetersStatus"] as string,
            errorMessage: isPartial ? null : TempData["ZoneMetersError"] as string,
            bulkResult: bulkResult,
            cancellationToken: cancellationToken,
            commandRequestId: isPartial ? null : commandRequestId);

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
    public async Task<IActionResult> SaveMeter(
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
        var identityResult = LoadIdentity("meters");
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
        if (normalizedMode == "edit" && !formInput.MeterId.HasValue)
        {
            ModelState.AddModelError("FormInput.MeterNumber", "Meter identifier is missing for update.");
        }

        if (formInput.InstalledDate.HasValue && formInput.InstalledDate.Value > DateOnly.FromDateTime(DateTime.Today))
        {
            ModelState.AddModelError("FormInput.InstalledDate", "Installed date cannot be in the future.");
        }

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
                formErrorMessage: null,
                statusMessage: null,
                errorMessage: null,
                cancellationToken);

            return View("Meters", invalidModel);
        }

        var trimmedMeterNumber = formInput.MeterNumber.Trim();
        var trimmedAddress = string.IsNullOrWhiteSpace(formInput.Address) ? null : formInput.Address.Trim();
        var trimmedTariff = string.IsNullOrWhiteSpace(formInput.TariffCategory) ? null : formInput.TariffCategory.Trim();

        ApiReadResult<MeterApiResponse> mutationResult;
        if (normalizedMode == "edit")
        {
            mutationResult = await apiClient.UpdateMeterAsync(
                formInput.MeterId!.Value,
                new UpdateMeterApiRequest(
                    trimmedMeterNumber,
                    formInput.OwnerUserId!.Value,
                    zoneId,
                    trimmedAddress,
                    formInput.InstalledDate,
                    trimmedTariff,
                    formInput.LastReading,
                    formInput.Latitude,
                    formInput.Longitude),
                cancellationToken);
        }
        else
        {
            var requestedStatus = string.Equals(formInput.Status, "Deactivated", StringComparison.OrdinalIgnoreCase)
                ? "Deactivated"
                : "Active";

            mutationResult = await apiClient.CreateMeterAsync(
                new CreateMeterApiRequest(
                    trimmedMeterNumber,
                    formInput.OwnerUserId!.Value,
                    zoneId,
                    trimmedAddress,
                    formInput.InstalledDate,
                    trimmedTariff,
                    requestedStatus,
                    formInput.LastReading,
                    formInput.Latitude,
                    formInput.Longitude),
                cancellationToken);
        }

        if (!mutationResult.IsSuccess || mutationResult.Value is null)
        {
            var (apiErrors, formBanner) = MapApiMutationErrors(
                mutationResult,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["MeterNumber"] = "MeterNumber",
                    ["OwnerUserId"] = "OwnerUserId",
                    ["Address"] = "Address",
                    ["TariffCategory"] = "TariffCategory",
                    ["InstalledDate"] = "InstalledDate",
                    ["LastReading"] = "LastReading",
                    ["Status"] = "Status",
                },
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["duplicate_meter_number"] = "MeterNumber",
                    ["owner_inactive"] = "OwnerUserId",
                },
                normalizedMode == "edit" ? "Could not update smart meter." : "Could not register smart meter.");

            var failedModel = await BuildMetersViewModelAsync(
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
                formErrors: apiErrors,
                formErrorMessage: formBanner,
                statusMessage: null,
                errorMessage: null,
                cancellationToken);

            return View("Meters", failedModel);
        }

        TempData["ZoneMetersStatus"] = normalizedMode == "edit"
            ? $"Updated meter \"{mutationResult.Value.MeterNumber}\"."
            : $"Registered meter \"{mutationResult.Value.MeterNumber}\" in your zone.";

        return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleMeterStatus(
        int meterId,
        string targetStatus,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("meters");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is null)
        {
            TempData["ZoneMetersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
        }

        var normalizedTarget = string.Equals(targetStatus?.Trim(), "Active", StringComparison.OrdinalIgnoreCase)
            ? "Active"
            : "Deactivated";

        var result = await apiClient.UpdateMeterStatusAsync(
            meterId,
            new UpdateMeterStatusApiRequest(normalizedTarget),
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneMetersError"] = result.ErrorMessage ?? "Unable to update meter status.";
        }
        else
        {
            TempData["ZoneMetersStatus"] = normalizedTarget == "Active"
                ? $"Activated meter \"{result.Value.MeterNumber}\"."
                : $"Deactivated meter \"{result.Value.MeterNumber}\".";
        }

        return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
    }

    [HttpGet]
    public async Task<IActionResult> ExportMetersCsv(
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("meters");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is not int zoneId)
        {
            TempData["ZoneMetersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir });
        }

        var trimmedSearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedStatus = AllowedStatuses.FirstOrDefault(s => string.Equals(s, status?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedSortBy = NormalizeMeterSortBy(sortBy);
        var normalizedSortDir = string.Equals(sortDir, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";

        var result = await apiClient.ExportMetersCsvAsync(
            new MeterPagedApiQuery
            {
                ZoneId = zoneId,
                Search = trimmedSearch,
                Status = normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortBy is not null ? normalizedSortDir : null,
            },
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneMetersError"] = result.ErrorMessage ?? "Unable to export zone meters CSV.";
            return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir });
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet]
    public async Task<IActionResult> DownloadMeterTemplate(CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("meters");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is null)
        {
            TempData["ZoneMetersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Meters));
        }

        var result = await apiClient.DownloadMeterTemplateAsync(cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneMetersError"] = result.ErrorMessage ?? "Unable to download meter CSV template.";
            return RedirectToAction(nameof(Meters));
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreviewMetersCsv(
        IFormFile? file,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("meters");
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

        var fileError = ValidateCsvUpload(file);
        MeterImportPreviewApiResponse? preview = null;
        string? importError = fileError;

        if (importError is null && file is not null)
        {
            await using var stream = file.OpenReadStream();
            var previewResult = await apiClient.PreviewMetersCsvAsync(stream, file.FileName, file.ContentType, cancellationToken);
            if (!previewResult.IsSuccess || previewResult.Value is null)
            {
                importError = previewResult.ErrorMessage ?? "Unable to preview meter CSV.";
            }
            else
            {
                preview = previewResult.Value;
            }
        }

        var payloadJson = preview is { CanConfirm: true, ValidCount: > 0 }
            ? JsonSerializer.Serialize(
                preview.Rows
                    .Where(r => r.IsValid)
                    .Select(r => new MeterImportRowApiInput(
                        r.RowNumber,
                        r.MeterNumber,
                        r.OwnerEmail,
                        r.Address,
                        r.InstalledDate,
                        r.TariffCategory,
                        r.Status,
                        r.LastReading))
                    .ToArray(),
                ImportJsonOptions)
            : null;

        var model = await BuildMetersViewModelAsync(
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
            formInput: new ZoneMeterPreviewFormInput { InstalledDate = DateOnly.FromDateTime(DateTime.Today), Status = "Active", LastReading = 0m },
            formErrors: new Dictionary<string, string>(),
            formErrorMessage: null,
            statusMessage: null,
            errorMessage: null,
            openImportModal: true,
            importPreview: preview,
            importPreviewPayloadJson: payloadJson,
            importErrorMessage: importError,
            bulkResult: null,
            cancellationToken: cancellationToken);

        return View("Meters", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmMetersImport(
        string? importRowsJson,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("meters");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is not int zoneId)
        {
            TempData["ZoneMetersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
        }

        MeterImportRowApiInput[]? rows = null;
        if (!string.IsNullOrWhiteSpace(importRowsJson))
        {
            try
            {
                rows = JsonSerializer.Deserialize<MeterImportRowApiInput[]>(importRowsJson, ImportJsonOptions);
            }
            catch (JsonException)
            {
                rows = null;
            }
        }

        if (rows is null || rows.Length == 0)
        {
            var emptyModel = await BuildMetersViewModelAsync(
                identityResult.Value,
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
                formInput: new ZoneMeterPreviewFormInput { InstalledDate = DateOnly.FromDateTime(DateTime.Today), Status = "Active", LastReading = 0m },
                formErrors: new Dictionary<string, string>(),
                formErrorMessage: null,
                statusMessage: null,
                errorMessage: null,
                openImportModal: true,
                importErrorMessage: "The preview batch is missing or stale. Please re-upload your CSV file.",
                cancellationToken: cancellationToken);
            return View("Meters", emptyModel);
        }

        var confirmResult = await apiClient.ConfirmMetersImportAsync(
            new ConfirmMeterImportApiRequest(rows),
            cancellationToken);

        if (!confirmResult.IsSuccess || confirmResult.Value is null)
        {
            var failedModel = await BuildMetersViewModelAsync(
                identityResult.Value,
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
                formInput: new ZoneMeterPreviewFormInput { InstalledDate = DateOnly.FromDateTime(DateTime.Today), Status = "Active", LastReading = 0m },
                formErrors: new Dictionary<string, string>(),
                formErrorMessage: null,
                statusMessage: null,
                errorMessage: null,
                openImportModal: true,
                importErrorMessage: confirmResult.ErrorMessage ?? "Import could not be confirmed. No records were saved.",
                cancellationToken: cancellationToken);
            return View("Meters", failedModel);
        }

        TempData["ZoneMetersStatus"] = $"Imported {confirmResult.Value.ImportedCount} meter(s) via CSV into your zone.";
        return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BulkDeactivateMeters(
        [FromForm] int[]? meterIds,
        string? reason = null,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("meters");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is null)
        {
            TempData["ZoneMetersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
        }

        var cleanIds = (meterIds ?? []).Where(id => id > 0).Distinct().ToArray();
        if (cleanIds.Length == 0)
        {
            TempData["ZoneMetersError"] = "Select at least one meter to bulk deactivate.";
            return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
        }

        var result = await apiClient.BulkDeactivateMetersAsync(
            new BulkDeactivateMetersApiRequest(cleanIds, string.IsNullOrWhiteSpace(reason) ? null : reason.Trim()),
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneMetersError"] = result.ErrorMessage ?? "Unable to complete bulk meter deactivation.";
        }
        else
        {
            var r = result.Value;
            TempData["ZoneMetersBulkResult"] = JsonSerializer.Serialize(r, ImportJsonOptions);
            if (r.FailedCount > 0)
            {
                TempData["ZoneMetersError"] = $"Bulk deactivation completed with partial failures: {r.SucceededCount} deactivated, {r.SkippedCount} skipped, {r.FailedCount} failed.";
            }
            else
            {
                TempData["ZoneMetersStatus"] = $"Deactivated {r.SucceededCount} meter(s)" + (r.SkippedCount > 0 ? $" ({r.SkippedCount} already deactivated)." : ".");
            }
        }

        return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SubmitMeterCommand(
        [FromForm] int[]? meterIds,
        string? commandType,
        string? idempotencyKey,
        string? search = null,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var routeValues = new { search, status, sortBy, sortDir, page, pageSize };
        var identityResult = LoadIdentity("meters");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is null)
        {
            TempData["ZoneMetersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Meters), routeValues);
        }

        var cleanIds = (meterIds ?? []).Where(id => id > 0).Distinct().ToArray();
        var normalizedType = commandType?.Trim();
        if (cleanIds.Length == 0)
        {
            TempData["ZoneMetersError"] = "Select at least one meter before sending a command.";
            return RedirectToAction(nameof(Meters), routeValues);
        }
        if (normalizedType is not ("PingMeter" or "RequestLatestReading"))
        {
            TempData["ZoneMetersError"] = "Choose a supported meter command.";
            return RedirectToAction(nameof(Meters), routeValues);
        }

        var submission = await apiClient.SubmitBulkMeterCommandAsync(
            new SubmitBulkMeterCommandApiRequest(
                normalizedType,
                cleanIds,
                Guid.TryParse(idempotencyKey, out var parsedKey) ? parsedKey.ToString("N") : Guid.NewGuid().ToString("N")),
            cancellationToken);

        if (!submission.IsSuccess || submission.Value is null)
        {
            TempData["ZoneMetersError"] = submission.ErrorMessage ?? "The command could not be submitted.";
        }
        else
        {
            TempData["ZoneMetersStatus"] = $"Command request #{submission.Value.RequestId} was queued for {submission.Value.TotalCount} meter(s).";
            return RedirectToAction(nameof(Meters), new { search, status, sortBy, sortDir, page, pageSize, commandRequestId = submission.Value.RequestId });
        }

        return RedirectToAction(nameof(Meters), routeValues);
    }

    [HttpGet]
    public async Task<IActionResult> MeterDetails(
        int id,
        string? range = "Week",
        int page = 1,
        int pageSize = 10,
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var isChartPartial = string.Equals(Request.Headers["X-MDMS-Chart-Partial"], "1", StringComparison.Ordinal);
        var identityResult = LoadIdentity("meters");
        var backUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.Action(nameof(Meters)) ?? "/Zone/Meters";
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
            var chartOnlyConfig = chartOnlyHasData ? BuildAnalyticsChartConfig(chartOnlyResult.Value, chartOnlyPoints) : null;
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
                        Url.Action(nameof(MeterDetails), new { id, range = selectedRange, page = normalizedPage, pageSize = normalizedPageSize, returnUrl = backUrl }))));
            }

            var partialTable = BuildReadingsTable(partialReadingsResult.Value, id, selectedRange, backUrl);
            return AsyncTablePartial(new AsyncTableRegionViewModel(
                partialTable,
                null,
                $"{partialReadingsResult.Value.TotalCount} readings",
                normalizedPageSize != 10,
                Url.Action(nameof(MeterDetails), new { id, range = selectedRange, returnUrl = backUrl }) ?? "#"));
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
                    $"Consumption trend ({chartResult.Value.Unit}).",
                    $"Line chart showing {selectedRange.ToLowerInvariant()} consumption for meter {meter.MeterNumber}",
                    new TimeRangeToggleViewModel("meter-usage-range", selectedRange, MeterDetailRanges),
                    BuildAnalyticsChartConfig(chartResult.Value, points));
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
            readingsTable = BuildReadingsTable(readingsResult.Value, meter.MeterId, selectedRange, backUrl);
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
            ExportErrorMessage = TempData["ZoneMeterDetailsError"] as string,
        });
    }

    [HttpGet]
    public async Task<IActionResult> ExportMeterUsageReport(
        int meterId,
        DateOnly? from = null,
        DateOnly? to = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        string format = "csv",
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("meters");
        var fallbackRedirect = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : (Url.Action(nameof(MeterDetails), new { id = meterId }) ?? "/Zone/Meters");

        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is not int)
        {
            TempData["ZoneMeterDetailsError"] = identityResult.ErrorMessage ?? "Zone context is unavailable for export.";
            return Redirect(fallbackRedirect);
        }

        var result = await apiClient.ExportMeterUsageReportAsync(
            meterId,
            from,
            to,
            search,
            sortBy,
            sortDir,
            format,
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneMeterDetailsError"] = result.ErrorMessage ?? "Unable to export meter report.";
            TempData["ZoneReportsError"] = result.ErrorMessage ?? "Unable to export meter report.";
            return Redirect(fallbackRedirect);
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet]
    public async Task<IActionResult> Users(
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = LoadIdentity("users");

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
                            "Sign in",
                            Url.Action("Login", "Account"))),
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
            formErrorMessage: null,
            statusMessage: isPartial ? null : TempData["ZoneUsersStatus"] as string,
            warningMessage: isPartial ? null : TempData["ZoneUsersWarning"] as string,
            errorMessage: isPartial ? null : TempData["ZoneUsersError"] as string,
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
    public async Task<IActionResult> SaveCustomer(
        [Bind(Prefix = "FormInput")] ZoneCustomerPreviewFormInput formInput,
        string formMode = "add",
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("users");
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
        if (normalizedMode == "add")
        {
            if (string.IsNullOrWhiteSpace(formInput.Email))
            {
                ModelState.AddModelError("FormInput.Email", "Email address is required.");
            }
        }
        else
        {
            ModelState.Remove("FormInput.Email");
            if (!formInput.UserId.HasValue)
            {
                ModelState.AddModelError("FormInput.FullName", "Customer identifier is missing for update.");
            }
        }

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
                formErrorMessage: null,
                statusMessage: null,
                warningMessage: null,
                errorMessage: null,
                cancellationToken);

            return View("Users", invalidModel);
        }

        var trimmedName = formInput.FullName.Trim();
        var trimmedPhone = string.IsNullOrWhiteSpace(formInput.Phone) ? null : formInput.Phone.Trim();

        ApiReadResult<UserMutationApiResponse> mutationResult;
        if (normalizedMode == "edit")
        {
            mutationResult = await apiClient.UpdateUserAsync(
                formInput.UserId!.Value,
                new UpdateUserApiRequest(trimmedName, trimmedPhone, "Consumer", zoneId),
                cancellationToken);
        }
        else
        {
            mutationResult = await apiClient.CreateUserAsync(
                new CreateUserApiRequest(trimmedName, formInput.Email.Trim(), trimmedPhone, "Consumer", zoneId, "razor"),
                cancellationToken);
        }

        if (!mutationResult.IsSuccess || mutationResult.Value is null)
        {
            var (apiErrors, formBanner) = MapApiMutationErrors(
                mutationResult,
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["FullName"] = "FullName",
                    ["Email"] = "Email",
                    ["Phone"] = "Phone",
                },
                new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                {
                    ["duplicate_email"] = "Email",
                },
                normalizedMode == "edit" ? "Could not update customer details." : "Could not create customer account.");

            var failedModel = await BuildUsersViewModelAsync(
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
                formErrors: apiErrors,
                formErrorMessage: formBanner,
                statusMessage: null,
                warningMessage: null,
                errorMessage: null,
                cancellationToken);

            return View("Users", failedModel);
        }

        var saved = mutationResult.Value;
        if (normalizedMode == "edit")
        {
            TempData["ZoneUsersStatus"] = $"Updated customer details for \"{saved.User.FullName}\".";
        }
        else
        {
            SetCustomerSetupDeliveryFeedback("created", saved);
        }

        return RedirectToAction(nameof(Users), new { search, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ToggleCustomerStatus(
        int userId,
        string targetStatus,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("users");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is null)
        {
            TempData["ZoneUsersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Users), new { search, sortBy, sortDir, page, pageSize });
        }

        var normalizedTarget = string.Equals(targetStatus?.Trim(), "Active", StringComparison.OrdinalIgnoreCase)
            ? "Active"
            : "Deactivated";

        var result = await apiClient.UpdateUserStatusAsync(
            userId,
            new UpdateUserStatusApiRequest(normalizedTarget),
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneUsersError"] = result.ErrorMessage ?? "Unable to update customer account status.";
        }
        else
        {
            var saved = result.Value;
            if (normalizedTarget == "Deactivated")
            {
                var meterSuffix = saved.AffectedMeterCount > 0
                    ? $" ({saved.AffectedMeterCount} assigned meter{(saved.AffectedMeterCount == 1 ? "" : "s")} also deactivated)"
                    : string.Empty;
                TempData["ZoneUsersStatus"] = $"Deactivated customer \"{saved.User.FullName}\"{meterSuffix}.";
            }
            else
            {
                TempData["ZoneUsersStatus"] = $"Activated customer \"{saved.User.FullName}\".";
            }
        }

        return RedirectToAction(nameof(Users), new { search, sortBy, sortDir, page, pageSize });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResendCustomerSetup(
        int userId,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("users");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is null)
        {
            TempData["ZoneUsersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Users), new { search, sortBy, sortDir, page, pageSize });
        }

        var result = await apiClient.ResendUserSetupAsync(
            userId,
            new ResendSetupApiRequest("razor"),
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneUsersError"] = result.ErrorMessage ?? "Unable to resend customer setup link.";
        }
        else
        {
            SetCustomerSetupDeliveryFeedback("refreshed", result.Value);
        }

        return RedirectToAction(nameof(Users), new { search, sortBy, sortDir, page, pageSize });
    }

    [HttpGet]
    public async Task<IActionResult> DownloadCustomerTemplate(CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("users");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is null)
        {
            TempData["ZoneUsersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Users));
        }

        var result = await apiClient.DownloadCustomerTemplateAsync(cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneUsersError"] = result.ErrorMessage ?? "Unable to download customer CSV template.";
            return RedirectToAction(nameof(Users));
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PreviewCustomersCsv(
        IFormFile? file,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("users");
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

        var fileError = ValidateCsvUpload(file);
        CustomerImportPreviewApiResponse? preview = null;
        string? importError = fileError;

        if (importError is null && file is not null)
        {
            await using var stream = file.OpenReadStream();
            var previewResult = await apiClient.PreviewCustomersCsvAsync(stream, file.FileName, file.ContentType, cancellationToken);
            if (!previewResult.IsSuccess || previewResult.Value is null)
            {
                importError = previewResult.ErrorMessage ?? "Unable to preview customer CSV.";
            }
            else
            {
                preview = previewResult.Value;
            }
        }

        var payloadJson = preview is { CanConfirm: true, ValidCount: > 0 }
            ? JsonSerializer.Serialize(
                preview.Rows
                    .Where(r => r.IsValid)
                    .Select(r => new CustomerImportRowApiInput(r.RowNumber, r.FullName, r.Email, r.Phone))
                    .ToArray(),
                ImportJsonOptions)
            : null;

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
            formErrorMessage: null,
            statusMessage: null,
            warningMessage: null,
            errorMessage: null,
            openImportModal: true,
            importPreview: preview,
            importPreviewPayloadJson: payloadJson,
            importErrorMessage: importError,
            cancellationToken: cancellationToken);

        return View("Users", model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmCustomersImport(
        string? importRowsJson,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("users");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is not int zoneId)
        {
            TempData["ZoneUsersError"] = identityResult.ErrorMessage ?? "Zone context is unavailable.";
            return RedirectToAction(nameof(Users), new { search, sortBy, sortDir, page, pageSize });
        }

        CustomerImportRowApiInput[]? rows = null;
        if (!string.IsNullOrWhiteSpace(importRowsJson))
        {
            try
            {
                rows = JsonSerializer.Deserialize<CustomerImportRowApiInput[]>(importRowsJson, ImportJsonOptions);
            }
            catch (JsonException)
            {
                rows = null;
            }
        }

        if (rows is null || rows.Length == 0)
        {
            var emptyModel = await BuildUsersViewModelAsync(
                identityResult.Value,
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
                formErrorMessage: null,
                statusMessage: null,
                warningMessage: null,
                errorMessage: null,
                openImportModal: true,
                importErrorMessage: "The preview batch is missing or stale. Please re-upload your CSV file.",
                cancellationToken: cancellationToken);
            return View("Users", emptyModel);
        }

        var confirmResult = await apiClient.ConfirmCustomersImportAsync(
            new ConfirmCustomerImportApiRequest(rows, "razor"),
            cancellationToken);

        if (!confirmResult.IsSuccess || confirmResult.Value is null)
        {
            var failedModel = await BuildUsersViewModelAsync(
                identityResult.Value,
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
                formErrorMessage: null,
                statusMessage: null,
                warningMessage: null,
                errorMessage: null,
                openImportModal: true,
                importErrorMessage: confirmResult.ErrorMessage ?? "Import could not be confirmed. No records were saved.",
                cancellationToken: cancellationToken);
            return View("Users", failedModel);
        }

        var result = confirmResult.Value;
        if (result.EmailFailureCount > 0)
        {
            TempData["ZoneUsersWarning"] = $"Imported {result.ImportedCount} customer(s) in Pending status, but {result.EmailFailureCount} setup email(s) failed to send. Use Resend Setup Link to retry.";
        }
        else
        {
            TempData["ZoneUsersStatus"] = $"Imported {result.ImportedCount} customer(s) in Pending status with setup links issued.";
        }

        return RedirectToAction(nameof(Users), new { search, sortBy, sortDir, page, pageSize });
    }

    [HttpGet]
    public async Task<IActionResult> UserDetails(
        int id,
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("users");
        var backUrl = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.Action(nameof(Users)) ?? "/Zone/Users";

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

        var currentDetailUrl = Url.Action(nameof(UserDetails), new { id = customer.UserId, returnUrl = backUrl }) ?? backUrl;
        var zoneMeters = (customer.Meters ?? []).Where(m => m.ZoneId == zoneId).ToArray();

        var summaryCards = new List<StatCardViewModel>
        {
            new("Total Meters", zoneMeters.Length.ToString("N0", CultureInfo.InvariantCulture), "Assigned in current zone", Icon: "gauge"),
            new("Active Meters", zoneMeters.Count(m => string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase)).ToString("N0", CultureInfo.InvariantCulture), "Currently reporting", Icon: "zap"),
            new("Account Status", customer.Status, customer.ZoneName is not null ? $"{customer.ZoneName} Zone" : null, Icon: "users"),
        };

        var rows = zoneMeters.Select(m =>
        {
            var meterDetailsUrl = Url.Action(nameof(MeterDetails), new
            {
                id = m.MeterId,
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
        DateOnly? from = null,
        DateOnly? to = null,
        int? meterId = null,
        int? year = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = LoadIdentity("reports");
        var selectedYear = year is >= 2000 and <= 2100 ? year.Value : DateTime.UtcNow.Year;
        var header = new PageHeaderViewModel(
            L["Nav_ReportsAnalytics"].Value,
            L["Zone_ReportsSubtitle"].Value,
            L["Role_ZoneAdminSubtitle"].Value);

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
                SelectedYear = selectedYear,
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
                SelectedYear = selectedYear,
            });
        }

        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 10;
        var normalizedSortBy = NormalizeReportSortBy(sortBy);
        var normalizedSortDir = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
        var resetUrl = Url.Action(nameof(Reports)) ?? "/Zone/Reports";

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
        var lifecycleTask = isPartial ? null : apiClient.GetMeterLifecycleAnalyticsAsync(year, zoneId, cancellationToken);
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

        var pendingTasks = new List<Task>(3);
        if (metersTask is not null) pendingTasks.Add(metersTask);
        if (lifecycleTask is not null) pendingTasks.Add(lifecycleTask);
        if (reportTask is not null) pendingTasks.Add(reportTask);
        if (pendingTasks.Count > 0)
        {
            await Task.WhenAll(pendingTasks);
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

        var (lifecycleChart, lifecycleError, effectiveYear, yearOptions, lifecycleSemantics) =
            BuildMeterLifecycleSection(lifecycleTask?.Result, selectedYear);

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
                ExportErrorMessage = TempData["ZoneReportsError"] as string,
                From = from,
                To = to,
                MeterId = meterId,
                SelectedYear = effectiveYear,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                HasActiveFilters = from.HasValue || to.HasValue || meterId.HasValue,
                ResetUrl = resetUrl,
                MeterOptions = meterOptions,
                YearOptions = yearOptions,
                PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
                SelectedMeterLabel = selectedMeterLabel,
                LifecycleDonutChart = lifecycleChart,
                LifecycleError = lifecycleError,
                LifecycleSemanticsNote = lifecycleSemantics,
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
                    new ErrorStateViewModel("Report summary unavailable", errMsg, "Retry", Url.Action(nameof(Reports), new { from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, year = effectiveYear, sortBy = normalizedSortBy, sortDir = normalizedSortDir, page = normalizedPage, pageSize = normalizedPageSize }))));
            }

            return View(new ZoneReportsViewModel
            {
                Identity = identity,
                Header = header,
                ReportError = errMsg,
                ExportErrorMessage = TempData["ZoneReportsError"] as string,
                From = from,
                To = to,
                MeterId = meterId,
                SelectedYear = effectiveYear,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
                HasActiveFilters = from.HasValue || to.HasValue || meterId.HasValue,
                ResetUrl = resetUrl,
                MeterOptions = meterOptions,
                YearOptions = yearOptions,
                PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
                SelectedMeterLabel = selectedMeterLabel,
                LifecycleDonutChart = lifecycleChart,
                LifecycleError = lifecycleError,
                LifecycleSemanticsNote = lifecycleSemantics,
            });
        }

        var report = reportResult.Value;
        var activeSort = normalizedSortBy ?? "totalConsumptionKwh";
        var effectiveFrom = from ?? report.From;
        var effectiveTo = to ?? report.To;
        var fromParam = effectiveFrom.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var toParam = effectiveTo.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        var currentReportUrl = Url.Action(nameof(Reports), new
        {
            from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            meterId,
            year = effectiveYear,
            sortBy = activeSort,
            sortDir = normalizedSortDir,
            page = normalizedPage,
            pageSize = normalizedPageSize,
        }) ?? resetUrl;

        var summaryColumns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("meterNumber", L["Meters_MeterId"].Value, activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, year = effectiveYear, sortBy = "meterNumber", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("ownerName", L["Meters_Owner"].Value, activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, year = effectiveYear, sortBy = "ownerName", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", L["Common_Status"].Value, activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, year = effectiveYear, sortBy = "status", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("totalConsumptionKwh", L["Zone_TotalUsage"].Value, activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, year = effectiveYear, sortBy = "totalConsumptionKwh", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("averageDailyKwh", L["Zone_AvgPerDay"].Value, activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, year = effectiveYear, sortBy = "averageDailyKwh", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("readingCount", L["Zone_Readings"].Value, activeSort, normalizedSortDir, dir => Url.Action(nameof(Reports), new { from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), meterId, year = effectiveYear, sortBy = "readingCount", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
        };

        var culture = CultureInfo.CurrentCulture;
        var summaryRows = report.MeterSummaries.Items.Select(r => new DataTableRowViewModel(
            r.MeterId.ToString(CultureInfo.InvariantCulture),
            new Dictionary<string, DataTableCellViewModel>
            {
                ["meterNumber"] = new(r.MeterNumber),
                ["ownerName"] = new(r.OwnerName),
                ["status"] = new(r.Status, r.Status),
                ["totalConsumptionKwh"] = new($"{r.TotalConsumptionKwh.ToString("N2", culture)} {report.Unit}"),
                ["averageDailyKwh"] = new($"{r.AverageDailyKwh.ToString("N2", culture)} {report.Unit}"),
                ["readingCount"] = new(r.ReadingCount.ToString("N0", culture)),
            },
            [
                new(L["Zone_ViewMeter"].Value, Url.Action(nameof(MeterDetails), new { id = r.MeterId, returnUrl = currentReportUrl }) ?? "#", Icon: "eye"),
            ])).ToArray();

        var summaryTable = new DataTableViewModel
        {
            Caption = L["Zone_MeterUsageSummaryHeading"].Value,
            Columns = summaryColumns,
            Rows = summaryRows,
            EmptyTitle = L["Zone_NoUsageRecordsTitle"].Value,
            EmptyDescription = L["Zone_NoUsageRecordsDesc"].Value,
            Pagination = BuildPagination(report.MeterSummaries, p => Url.Action(nameof(Reports), new
            {
                from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                meterId,
                year = effectiveYear,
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
        var periodLabel = ChartContextHelper.FormatDateRange(report.From, report.To) ?? $"{report.From:dd MMM yyyy} – {report.To:dd MMM yyyy}";
        var granularityLabel = ChartContextHelper.FormatGranularityLabel("daily");
        var totalDisplay = $"{report.TotalConsumptionKwh.ToString("N2", CultureInfo.InvariantCulture)} {report.Unit}";
        var avgDailyDisplay = $"{report.AverageDailyConsumptionKwh.ToString("N2", CultureInfo.InvariantCulture)} {report.Unit}/day";

        ChartCardViewModel? trendChart = hasChartData
            ? new ChartCardViewModel(
                "zone-reports-trend-chart",
                "Energy Usage Trend",
                    $"{selectedMeterLabel} · {granularityLabel} ({report.Unit})",
                    $"Line chart showing zone energy usage trend for {report.Unit}",
                null,
                new ChartConfigViewModel(
                    "line",
                    points.Select(p => p.Label).ToArray(),
                    [
                        new ChartDatasetViewModel(
                            $"Current ({report.From:dd MMM yyyy} – {report.To:dd MMM yyyy})",
                            points.Select(p => p.CurrentKwh).ToArray(),
                            ColorToken: "--chart-1",
                            Fill: true),
                        new ChartDatasetViewModel(
                            $"Previous ({report.From.AddDays(-((report.To.DayNumber - report.From.DayNumber + 1))):dd MMM yyyy} – {report.From.AddDays(-1):dd MMM yyyy})",
                            points.Select(p => p.PreviousKwh).ToArray(),
                            ColorToken: "--chart-4",
                            Fill: false),
                    ],
                    report.Unit))
            : null;

        var summaryCards = new List<StatCardViewModel>
        {
            new("Total Consumption", totalDisplay, periodLabel, Icon: "zap"),
            new("Average Daily Usage", avgDailyDisplay, $"{report.ActiveMeterCount} active of {report.MeterCount} meters", Icon: "gauge"),
            new("Readings Included", report.ReadingCount.ToString("N0", CultureInfo.InvariantCulture), selectedMeterLabel, Icon: "activity"),
        };

        var exportCsvUrl = Url.Action(nameof(ExportZoneUsageReport), new
        {
            from = fromParam,
            to = toParam,
            meterId,
            sortBy = activeSort,
            sortDir = normalizedSortDir,
            format = "csv",
            returnUrl = currentReportUrl,
        }) ?? "#";

        var exportPdfUrl = Url.Action(nameof(ExportZoneUsageReport), new
        {
            from = fromParam,
            to = toParam,
            meterId,
            sortBy = activeSort,
            sortDir = normalizedSortDir,
            format = "pdf",
            returnUrl = currentReportUrl,
        }) ?? "#";

        string? meterExportCsvUrl = meterId.HasValue
            ? Url.Action(nameof(ExportMeterUsageReport), new
            {
                meterId = meterId.Value,
                from = fromParam,
                to = toParam,
                format = "csv",
                returnUrl = currentReportUrl,
            })
            : null;

        string? meterExportPdfUrl = meterId.HasValue
            ? Url.Action(nameof(ExportMeterUsageReport), new
            {
                meterId = meterId.Value,
                from = fromParam,
                to = toParam,
                format = "pdf",
                returnUrl = currentReportUrl,
            })
            : null;

        return View(new ZoneReportsViewModel
        {
            Identity = identity,
            Header = header,
            ExportErrorMessage = TempData["ZoneReportsError"] as string,
            From = effectiveFrom,
            To = effectiveTo,
            MeterId = meterId,
            SelectedYear = effectiveYear,
            SortBy = activeSort,
            SortDir = normalizedSortDir,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            HasActiveFilters = from.HasValue || to.HasValue || meterId.HasValue,
            ResetUrl = resetUrl,
            MeterOptions = meterOptions,
            YearOptions = yearOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            SummaryCards = summaryCards,
            TrendChart = trendChart,
            HasChartData = hasChartData,
            LifecycleDonutChart = lifecycleChart,
            LifecycleError = lifecycleError,
            LifecycleSemanticsNote = lifecycleSemantics,
            ExportCsvUrl = exportCsvUrl,
            ExportPdfUrl = exportPdfUrl,
            MeterExportCsvUrl = meterExportCsvUrl,
            MeterExportPdfUrl = meterExportPdfUrl,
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
    public async Task<IActionResult> ExportZoneUsageReport(
        DateOnly? from = null,
        DateOnly? to = null,
        int? meterId = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        string format = "csv",
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("reports");
        var fallbackRedirect = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : (Url.Action(nameof(Reports)) ?? "/Zone/Reports");

        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is not int zoneId)
        {
            TempData["ZoneReportsError"] = identityResult.ErrorMessage ?? "Zone context is unavailable for export.";
            return Redirect(fallbackRedirect);
        }

        var result = await apiClient.ExportZoneUsageReportAsync(
            zoneId,
            from,
            to,
            meterId,
            search,
            sortBy,
            sortDir,
            format,
            cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneReportsError"] = result.ErrorMessage ?? "Unable to export zone usage report.";
            return Redirect(fallbackRedirect);
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet]
    public async Task<IActionResult> Alerts(
        string? severity = null,
        string? ruleType = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var isPartial = IsAsyncTablePartialRequest();
        var identityResult = LoadIdentity("alerts");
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

        var allowedSeverities = new[] { "Critical", "Warning", "Info" };
        var allowedRuleTypes = new[] { "HighConsumption", "LowConsumption", "AbnormalFrequency", "InactiveMeter", "Manual" };
        var allowedAlertStatuses = new[] { "Open", "Acknowledged", "Resolved" };
        var normalizedSeverity = allowedSeverities.FirstOrDefault(s => string.Equals(s, severity?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedRuleType = allowedRuleTypes.FirstOrDefault(s => string.Equals(s, ruleType?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedStatus = allowedAlertStatuses.FirstOrDefault(s => string.Equals(s, status?.Trim(), StringComparison.OrdinalIgnoreCase));
        var normalizedSortBy = NormalizeAlertSortBy(sortBy) ?? "createdAt";
        var normalizedSortDir = string.Equals(sortDir, "asc", StringComparison.OrdinalIgnoreCase) ? "asc" : "desc";
        var normalizedPage = page < 1 ? 1 : page;
        var normalizedPageSize = AllowedPageSizes.Contains(pageSize) ? pageSize : 10;
        var resetUrl = Url.Action(nameof(Alerts)) ?? "/Zone/Alerts";

        var alertsResult = await apiClient.GetAlertsPagedAsync(
            new AlertPagedApiQuery
            {
                ZoneId = zoneId,
                Severity = normalizedSeverity,
                RuleType = normalizedRuleType,
                Status = normalizedStatus,
                From = from,
                To = to,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = normalizedPage,
                PageSize = normalizedPageSize,
            },
            cancellationToken);

        var columns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("title", L["Zone_AlertColumn"].Value, normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { severity = normalizedSeverity, ruleType = normalizedRuleType, status = normalizedStatus, from, to, sortBy = "title", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            new("meter", L["EndUser_MeterLabel"].Value),
            BuildSortableColumn("severity", L["Zone_Severity"].Value, normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { severity = normalizedSeverity, ruleType = normalizedRuleType, status = normalizedStatus, from, to, sortBy = "severity", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", L["Common_Status"].Value, normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { severity = normalizedSeverity, ruleType = normalizedRuleType, status = normalizedStatus, from, to, sortBy = "status", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("createdAt", L["Zone_CreatedIst"].Value, normalizedSortBy, normalizedSortDir, dir => Url.Action(nameof(Alerts), new { severity = normalizedSeverity, ruleType = normalizedRuleType, status = normalizedStatus, from, to, sortBy = "createdAt", sortDir = dir, page = 1, pageSize = normalizedPageSize }) ?? "#"),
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
                var currentListUrl = Url.Action(nameof(Alerts), new
                {
                    severity = normalizedSeverity,
                    ruleType = normalizedRuleType,
                    status = normalizedStatus,
                    from,
                    to,
                    sortBy = normalizedSortBy,
                    sortDir = normalizedSortDir,
                    page = normalizedPage,
                    pageSize = normalizedPageSize,
                }) ?? resetUrl;

                var rowActions = new List<DataTableActionViewModel>();
                if (string.Equals(a.Status, "Open", StringComparison.OrdinalIgnoreCase))
                {
                    rowActions.Add(new DataTableActionViewModel(
                        L["Zone_Acknowledge"].Value,
                        "#",
                        Icon: "check",
                        DialogTarget: "zone-alert-action-modal",
                        DataAttributes: new Dictionary<string, string>
                        {
                            ["alert-id"] = a.AlertId.ToString(CultureInfo.InvariantCulture),
                            ["alert-title"] = a.Title,
                            ["alert-action"] = "Acknowledged",
                        }));
                    rowActions.Add(new DataTableActionViewModel(
                        L["Zone_Resolve"].Value,
                        "#",
                        Icon: "check",
                        DialogTarget: "zone-alert-action-modal",
                        DataAttributes: new Dictionary<string, string>
                        {
                            ["alert-id"] = a.AlertId.ToString(CultureInfo.InvariantCulture),
                            ["alert-title"] = a.Title,
                            ["alert-action"] = "Resolved",
                        }));
                }
                else if (string.Equals(a.Status, "Acknowledged", StringComparison.OrdinalIgnoreCase))
                {
                    rowActions.Add(new DataTableActionViewModel(
                        L["Zone_Resolve"].Value,
                        "#",
                        Icon: "check",
                        DialogTarget: "zone-alert-action-modal",
                        DataAttributes: new Dictionary<string, string>
                        {
                            ["alert-id"] = a.AlertId.ToString(CultureInfo.InvariantCulture),
                            ["alert-title"] = a.Title,
                            ["alert-action"] = "Resolved",
                        }));
                }

                if (a.MeterId.HasValue)
                {
                    rowActions.Add(new DataTableActionViewModel(
                        L["Zone_ViewMeter"].Value,
                        Url.Action(nameof(MeterDetails), new
                        {
                            id = a.MeterId.Value,
                            returnUrl = currentListUrl,
                        }) ?? "#",
                        Icon: "eye",
                        SeparatorBefore: rowActions.Count > 0));
                }

                rows.Add(new DataTableRowViewModel(
                    a.AlertId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["title"] = new(string.Join(" · ", new[] { a.Title, a.RuleType?.Replace("Consumption", " Consumption").Replace("Frequency", " Frequency").Replace("Meter", " Meter"), a.OwnerName }.Where(value => !string.IsNullOrWhiteSpace(value)))),
                        ["meter"] = new(string.IsNullOrWhiteSpace(a.MeterNumber) ? "Zone-wide" : a.MeterNumber),
                        ["severity"] = new(a.Severity, a.Severity),
                        ["status"] = new(a.Status, a.Status),
                        ["createdAt"] = new(FormatIstTimestamp(a.CreatedAt)),
                    },
                    rowActions.Count > 0 ? rowActions : null));
            }

            pagination = BuildPagination(paged, p => Url.Action(nameof(Alerts), new
            {
                severity = normalizedSeverity,
                ruleType = normalizedRuleType,
                status = normalizedStatus,
                from,
                to,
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
            EmptyDescription = "No operational alerts match the selected rule, severity, status, search, or creation date range in your zone.",
            Pagination = pagination,
        };

        if (isPartial)
        {
            var showReset = normalizedSeverity is not null || normalizedRuleType is not null || normalizedStatus is not null || from.HasValue || to.HasValue || normalizedPageSize != 10;
            ErrorStateViewModel? regionError = alertsError is not null
                ? new ErrorStateViewModel("Alerts could not be loaded", alertsError, "Retry", Url.Action(nameof(Alerts), new { severity = normalizedSeverity, ruleType = normalizedRuleType, status = normalizedStatus, from, to, sortBy = normalizedSortBy, sortDir = normalizedSortDir, page = normalizedPage, pageSize = normalizedPageSize }))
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

        var ruleTypeOptions = new List<SelectOptionViewModel>
        {
            new("", "All rules", string.IsNullOrWhiteSpace(normalizedRuleType)),
        };
        foreach (var ruleTypeOption in allowedRuleTypes)
        {
            ruleTypeOptions.Add(new SelectOptionViewModel(ruleTypeOption, ruleTypeOption, string.Equals(normalizedRuleType, ruleTypeOption, StringComparison.OrdinalIgnoreCase)));
        }

        return View(new ZoneAlertsViewModel
        {
            Identity = identity,
            AlertsError = alertsError,
            Header = header,
            AlertsTable = table,
            TotalCount = totalCount,
            Severity = normalizedSeverity,
            RuleType = normalizedRuleType,
            Status = normalizedStatus,
            From = from,
            To = to,
            SortBy = normalizedSortBy,
            SortDir = normalizedSortDir,
            Page = normalizedPage,
            PageSize = normalizedPageSize,
            HasActiveFilters = normalizedSeverity is not null || normalizedRuleType is not null || normalizedStatus is not null || from.HasValue || to.HasValue,
            ResetUrl = resetUrl,
            SeverityOptions = severityOptions,
            RuleTypeOptions = ruleTypeOptions,
            StatusOptions = statusOptions,
            PageSizeOptions = BuildPageSizeOptions(normalizedPageSize),
            StatusMessage = TempData["ZoneAlertsStatus"] as string,
            ErrorMessage = TempData["ZoneAlertsError"] as string,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateAlertStatus(
        int alertId,
        string targetStatus,
        string? notes = null,
        string? severity = null,
        string? ruleType = null,
        string? status = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string? sortBy = null,
        string? sortDir = null,
        int page = 1,
        int pageSize = 10,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("alerts");
        if (!identityResult.IsSuccess || identityResult.Value?.ZoneId is not int)
        {
            TempData["ZoneAlertsError"] = identityResult.ErrorMessage ?? "Zone context unavailable for updating alerts.";
            return RedirectToAction(nameof(Alerts), new { severity, ruleType, status, from, to, sortBy, sortDir, page, pageSize });
        }

        var trimmedNotes = string.IsNullOrWhiteSpace(notes) ? null : notes.Trim();
        if (trimmedNotes is { Length: > 300 })
        {
            TempData["ZoneAlertsError"] = "Notes cannot exceed 300 characters.";
            return RedirectToAction(nameof(Alerts), new { severity, ruleType, status, from, to, sortBy, sortDir, page, pageSize });
        }

        var request = new UpdateAlertStatusApiRequest(targetStatus, trimmedNotes);
        var result = string.Equals(targetStatus, "Acknowledged", StringComparison.OrdinalIgnoreCase)
            ? await apiClient.AcknowledgeAlertAsync(alertId, request, cancellationToken)
            : await apiClient.ResolveAlertAsync(alertId, request, cancellationToken);

        if (!result.IsSuccess || result.Value is null)
        {
            TempData["ZoneAlertsError"] = result.ErrorMessage ?? "Unable to update alert status.";
        }
        else
        {
            TempData["ZoneAlertsStatus"] = $"Alert #{result.Value.AlertId} marked as {result.Value.Status}.";
        }

        return RedirectToAction(nameof(Alerts), new { severity, ruleType, status, from, to, sortBy, sortDir, page, pageSize });
    }

    [HttpGet]
    public async Task<IActionResult> Settings(CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("settings");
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

        var resetUrl = Url.Action(nameof(Settings)) ?? "/Zone/Settings";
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
            StatusMessage = TempData["ZoneSettingsStatus"] as string,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SaveSettings(
        [Bind(Prefix = "FormInput")] ZoneSettingsPreviewFormInput formInput,
        CancellationToken cancellationToken = default)
    {
        var identityResult = LoadIdentity("settings");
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
        var resetUrl = Url.Action(nameof(Settings)) ?? "/Zone/Settings";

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

        var request = new UpdateZoneSettingApiRequest(
            formInput.HighConsumptionThreshold,
            formInput.LowConsumptionThreshold,
            formInput.AbnormalReadingFrequency,
            formInput.InactiveMeterDuration,
            formInput.EmailNotifications,
            formInput.SmsNotifications);

        var saveResult = await apiClient.UpdateZoneSettingAsync(zoneId, request, cancellationToken);
        if (!saveResult.IsSuccess || saveResult.Value is null)
        {
            var fieldMap = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            {
                ["highConsumptionThreshold"] = "HighConsumptionThreshold",
                ["lowConsumptionThreshold"] = "LowConsumptionThreshold",
                ["abnormalReadingFrequency"] = "AbnormalReadingFrequency",
                ["inactiveMeterDuration"] = "InactiveMeterDuration",
            };
            var (mappedErrors, bannerError) = MapApiMutationErrors(
                saveResult,
                fieldMap,
                new Dictionary<string, string>(),
                "Zone settings could not be saved.");

            return View("Settings", new ZoneSettingsViewModel
            {
                Identity = identity,
                Header = new PageHeaderViewModel("Zone Settings", $"Alert thresholds and notification preferences for {zoneName} Zone.", "Zone Administration"),
                ZoneName = zoneName,
                ZoneStatus = zoneStatus,
                ResetUrl = resetUrl,
                FormInput = formInput,
                FormErrors = mappedErrors,
                SaveErrorMessage = bannerError,
                ValidationErrorSummary = mappedErrors.Count > 0 ? "Please correct the highlighted threshold fields below." : null,
            });
        }

        TempData["ZoneSettingsStatus"] = $"Settings saved for {zoneName} Zone.";
        return RedirectToAction(nameof(Settings));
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
        string? formErrorMessage,
        string? statusMessage,
        string? errorMessage,
        CancellationToken cancellationToken,
        bool openImportModal = false,
        MeterImportPreviewApiResponse? importPreview = null,
        string? importPreviewPayloadJson = null,
        string? importErrorMessage = null,
        BulkMeterDeactivationApiResponse? bulkResult = null,
        long? commandRequestId = null)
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

        ApiReadResult<PagedApiResponse<BulkMeterCommandRequestApiResponse>>? commandHistoryResult = null;
        ApiReadResult<BulkMeterCommandSummaryApiResponse>? selectedCommandResult = null;
        ApiReadResult<PagedApiResponse<MeterCommandApiResponse>>? selectedCommandItemsResult = null;
        if (!skipOwnersLookup)
        {
            commandHistoryResult = await apiClient.GetBulkMeterCommandsPagedAsync(
                new BulkMeterCommandPagedApiQuery { ZoneId = zoneId, Page = 1, PageSize = 10, SortBy = "createdAtUtc", SortDir = "desc" },
                cancellationToken);
            if (commandRequestId is > 0)
            {
                selectedCommandResult = await apiClient.GetBulkMeterCommandSummaryAsync(commandRequestId.Value, cancellationToken);
                selectedCommandItemsResult = await apiClient.GetMeterCommandsPagedAsync(
                    commandRequestId.Value,
                    new MeterCommandPagedApiQuery { Page = 1, PageSize = 100, SortBy = "meterNumber", SortDir = "asc" },
                    cancellationToken);
            }
        }

        var metersResult = metersTask.Result;
        var currentListUrl = Url.Action(nameof(Meters), new
        {
            search = trimmedSearch,
            status = normalizedStatus,
            sortBy = normalizedSortBy,
            sortDir = normalizedSortBy is not null ? normalizedSortDir : null,
            page = normalizedPage,
            pageSize = normalizedPageSize,
        }) ?? "/Zone/Meters";

        var resetUrl = Url.Action(nameof(Meters)) ?? "/Zone/Meters";

        var columns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("meterNumber", L["Meters_MeterId"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { search = trimmedSearch, status = normalizedStatus, sortBy = "meterNumber", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("ownerName", L["Meters_Owner"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { search = trimmedSearch, status = normalizedStatus, sortBy = "ownerName", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", L["Common_Status"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { search = trimmedSearch, status = normalizedStatus, sortBy = "status", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("lastReading", L["Meters_LastReading"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Meters), new { search = trimmedSearch, status = normalizedStatus, sortBy = "lastReading", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
        };

        var rows = new List<DataTableRowViewModel>();
        PaginationViewModel? pagination = null;
        var totalCount = 0;
        string? metersError = null;

        if (!metersResult.IsSuccess || metersResult.Value is null)
        {
            metersError = metersResult.ErrorMessage ?? L["Zone_NoMeterDataReturned"].Value;
        }
        else
        {
            var paged = metersResult.Value;
            totalCount = paged.TotalCount;

            foreach (var m in paged.Items)
            {
                var isDeactivated = string.Equals(m.Status, "Deactivated", StringComparison.OrdinalIgnoreCase);
                var toggleAction = isDeactivated ? L["Common_Activate"].Value : L["Common_Deactivate"].Value;
                var detailsUrl = Url.Action(nameof(MeterDetails), new
                {
                    id = m.MeterId,
                    returnUrl = currentListUrl,
                }) ?? "#";

                rows.Add(new DataTableRowViewModel(
                    m.MeterId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["meterNumber"] = new(m.MeterNumber),
                        ["ownerName"] = new(m.OwnerName),
                        ["status"] = new(m.Status, m.Status),
                        ["lastReading"] = new(m.LastReading.HasValue ? $"{m.LastReading.Value.ToString("N2", CultureInfo.CurrentCulture)} kWh" : "—"),
                    },
                    [
                        new(L["Meters_ViewDetails"].Value, detailsUrl, Icon: "eye"),
                        new(L["Common_Edit"].Value, "#", DialogTarget: "zone-meter-form-modal", Icon: "pencil", DataAttributes: new Dictionary<string, string>
                        {
                            ["meter-edit-id"] = m.MeterId.ToString(CultureInfo.InvariantCulture),
                            ["meter-number"] = m.MeterNumber,
                            ["meter-owner-id"] = m.OwnerUserId.ToString(CultureInfo.InvariantCulture),
                            ["meter-tariff"] = m.TariffCategory ?? string.Empty,
                            ["meter-installed"] = m.InstalledDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? string.Empty,
                            ["meter-address"] = m.Address ?? string.Empty,
                            ["meter-status"] = m.Status,
                            ["meter-last-reading"] = (m.LastReading ?? 0m).ToString(CultureInfo.InvariantCulture),
                            ["meter-latitude"] = m.Latitude?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                            ["meter-longitude"] = m.Longitude?.ToString(CultureInfo.InvariantCulture) ?? string.Empty,
                        }),
                        new(toggleAction, "#", Variant: isDeactivated ? null : "destructive", DialogTarget: "zone-meter-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                        {
                            ["meter-toggle-id"] = m.MeterId.ToString(CultureInfo.InvariantCulture),
                            ["meter-toggle-number"] = m.MeterNumber,
                            ["meter-toggle-owner"] = m.OwnerName,
                            ["meter-toggle-action"] = toggleAction,
                            ["meter-toggle-target"] = isDeactivated ? "Active" : "Deactivated",
                        }),
                    ]));
            }

            pagination = BuildPagination(paged, p => Url.Action(nameof(Meters), new
            {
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
            new("", L["Zone_SelectZoneCustomer"].Value, !formInput.OwnerUserId.HasValue),
        };
        if (ownersTask?.Result is { IsSuccess: true, Value: not null } ownersRes)
        {
            foreach (var c in ownersRes.Value.Where(u => string.Equals(u.Role, "Consumer", StringComparison.OrdinalIgnoreCase)).OrderBy(u => u.FullName))
            {
                var statusSuffix = string.Equals(c.Status, "Active", StringComparison.OrdinalIgnoreCase)
                    ? string.Empty
                    : $" · {c.Status}";
                ownerOptions.Add(new SelectOptionViewModel(
                    c.UserId.ToString(CultureInfo.InvariantCulture),
                    $"{c.FullName} (#{c.UserId}{statusSuffix})",
                    formInput.OwnerUserId == c.UserId));
            }
        }

        var tariffOptions = new List<SelectOptionViewModel>
        {
            new("", L["Zone_SelectTariffCategory"].Value, string.IsNullOrWhiteSpace(formInput.TariffCategory)),
        };
        foreach (var t in AllowedTariffs)
        {
            tariffOptions.Add(new SelectOptionViewModel(t, L[$"Tariff_{t}"].Value, string.Equals(formInput.TariffCategory, t, StringComparison.OrdinalIgnoreCase)));
        }

        var meterStatusOptions = new List<SelectOptionViewModel>();
        foreach (var s in AllowedStatuses)
        {
            meterStatusOptions.Add(new SelectOptionViewModel(s, L[$"Status_{s}"].Value, string.Equals(formInput.Status, s, StringComparison.OrdinalIgnoreCase)));
        }

        return new ZoneMetersViewModel
        {
            Identity = identity,
            MetersError = metersError,
            Header = new PageHeaderViewModel(
                L["Nav_MeterManagement"].Value,
                L["Zone_MetersSubtitle"].Value,
                L["Role_ZoneAdminSubtitle"].Value,
                L["Zone_AddMeter"].Value,
                ActionDialogTarget: "zone-meter-form-modal"),
            MetersTable = new DataTableViewModel
            {
                Caption = L["Zone_MeterInventoryHeading"].Value,
                Columns = columns,
                Rows = rows,
                Selectable = true,
                EmptyTitle = L["Zone_NoMetersFoundTitle"].Value,
                EmptyDescription = L["Zone_NoMetersFoundDesc"].Value,
                Pagination = pagination,
            },
            CommandHistory = commandHistoryResult is { IsSuccess: true, Value: not null } ? commandHistoryResult.Value : null,
            SelectedCommand = selectedCommandResult is { IsSuccess: true, Value: not null } ? selectedCommandResult.Value : null,
            SelectedCommandResults = selectedCommandItemsResult is { IsSuccess: true, Value: not null } ? selectedCommandItemsResult.Value.Items : [],
            CommandHistoryError = commandHistoryResult is { IsSuccess: false }
                ? commandHistoryResult.ErrorMessage
                : selectedCommandResult is { IsSuccess: false }
                    ? selectedCommandResult.ErrorMessage
                    : selectedCommandItemsResult is { IsSuccess: false }
                        ? selectedCommandItemsResult.ErrorMessage
                        : null,
            CommandRequestId = commandRequestId,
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
            MeterStatusOptions = meterStatusOptions,
            FormInput = formInput,
            FormErrors = formErrors,
            OpenFormModal = openFormModal,
            FormMode = formMode,
            FormErrorMessage = formErrorMessage,
            StatusMessage = statusMessage,
            ErrorMessage = errorMessage,
            OpenImportModal = openImportModal,
            ImportPreview = importPreview,
            ImportPreviewPayloadJson = importPreviewPayloadJson,
            ImportErrorMessage = importErrorMessage,
            BulkResult = bulkResult,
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
        string? formErrorMessage,
        string? statusMessage,
        string? warningMessage,
        string? errorMessage,
        CancellationToken cancellationToken,
        bool openImportModal = false,
        CustomerImportPreviewApiResponse? importPreview = null,
        string? importPreviewPayloadJson = null,
        string? importErrorMessage = null)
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
            search = trimmedSearch,
            sortBy = normalizedSortBy,
            sortDir = normalizedSortBy is not null ? normalizedSortDir : null,
            page = normalizedPage,
            pageSize = normalizedPageSize,
        }) ?? "/Zone/Users";

        var resetUrl = Url.Action(nameof(Users)) ?? "/Zone/Users";

        var columns = new List<DataTableColumnViewModel>
        {
            BuildSortableColumn("userId", L["Profile_IdConsumer"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { search = trimmedSearch, sortBy = "userId", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("fullName", L["Zone_NameLabel"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { search = trimmedSearch, sortBy = "fullName", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("email", L["Common_Email"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { search = trimmedSearch, sortBy = "email", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            new("phone", L["Common_Phone"].Value),
            BuildSortableColumn("meterCount", L["EndUser_MetersLabel"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { search = trimmedSearch, sortBy = "meterCount", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
            BuildSortableColumn("status", L["Common_Status"].Value, normalizedSortBy, normalizedSortDir, p => Url.Action(nameof(Users), new { search = trimmedSearch, sortBy = "status", sortDir = p, page = 1, pageSize = normalizedPageSize }) ?? "#"),
        };

        var rows = new List<DataTableRowViewModel>();
        PaginationViewModel? pagination = null;
        var totalCount = 0;
        string? usersError = null;

        if (!usersResult.IsSuccess || usersResult.Value is null)
        {
            usersError = usersResult.ErrorMessage ?? L["Zone_NoCustomerDataReturned"].Value;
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
                    returnUrl = currentListUrl,
                }) ?? "#";

                var isDeactivated = string.Equals(u.Status, "Deactivated", StringComparison.OrdinalIgnoreCase);
                var isPending = string.Equals(u.Status, "Pending", StringComparison.OrdinalIgnoreCase);
                var toggleAction = isDeactivated ? L["Common_Activate"].Value : L["Common_Deactivate"].Value;
                var toggleTarget = isDeactivated ? "Active" : "Deactivated";

                var rowActions = new List<DataTableActionViewModel>
                {
                    new(L["Common_View"].Value, detailsUrl, Icon: "eye"),
                    new(L["Common_Edit"].Value, "#", DialogTarget: "zone-customer-form-modal", Icon: "pencil", DataAttributes: new Dictionary<string, string>
                    {
                        ["customer-edit-id"] = u.UserId.ToString(CultureInfo.InvariantCulture),
                        ["customer-name"] = u.FullName,
                        ["customer-email"] = u.Email,
                        ["customer-phone"] = u.Phone ?? string.Empty,
                        ["customer-status"] = u.Status,
                    }),
                };

                if (isPending)
                {
                    rowActions.Add(new(L["Zone_ResendSetupLink"].Value, "#", DialogTarget: "zone-customer-resend-confirm-dialog", Icon: "mail", DataAttributes: new Dictionary<string, string>
                    {
                        ["customer-resend-id"] = u.UserId.ToString(CultureInfo.InvariantCulture),
                        ["customer-resend-name"] = u.FullName,
                        ["customer-resend-email"] = u.Email,
                    }));
                }

                rowActions.Add(new(toggleAction, "#", Variant: isDeactivated ? null : "destructive", DialogTarget: "zone-customer-status-confirm-dialog", Icon: "power", SeparatorBefore: true, DataAttributes: new Dictionary<string, string>
                {
                    ["customer-toggle-id"] = u.UserId.ToString(CultureInfo.InvariantCulture),
                    ["customer-toggle-name"] = u.FullName,
                    ["customer-toggle-email"] = u.Email,
                    ["customer-toggle-action"] = toggleAction,
                    ["customer-toggle-target"] = toggleTarget,
                    ["customer-toggle-meters"] = u.MeterCount.ToString(CultureInfo.InvariantCulture),
                }));

                rows.Add(new DataTableRowViewModel(
                    u.UserId.ToString(CultureInfo.InvariantCulture),
                    new Dictionary<string, DataTableCellViewModel>
                    {
                        ["userId"] = new($"#{u.UserId}"),
                        ["fullName"] = new(u.FullName),
                        ["email"] = new(u.Email),
                        ["phone"] = new(string.IsNullOrWhiteSpace(u.Phone) ? "—" : u.Phone),
                        ["meterCount"] = new(u.MeterCount.ToString("N0", CultureInfo.CurrentCulture)),
                        ["status"] = new(u.Status, u.Status),
                    },
                    rowActions));
            }

            pagination = BuildPagination(paged, p => Url.Action(nameof(Users), new
            {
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
            statusOptions.Add(new SelectOptionViewModel(s, L[$"Status_{s}"].Value, string.Equals(formInput.Status, s, StringComparison.OrdinalIgnoreCase)));
        }

        return new ZoneUsersViewModel
        {
            Identity = identity,
            UsersError = usersError,
            Header = new PageHeaderViewModel(
                L["Nav_UserManagement"].Value,
                L["Zone_UsersSubtitle"].Value,
                L["Role_ZoneAdminSubtitle"].Value,
                L["Zone_AddCustomer"].Value,
                ActionDialogTarget: "zone-customer-form-modal"),
            UsersTable = new DataTableViewModel
            {
                Caption = L["Zone_CustomersHeading"].Value,
                Columns = columns,
                Rows = rows,
                EmptyTitle = L["Zone_NoCustomersFoundTitle"].Value,
                EmptyDescription = L["Zone_NoCustomersFoundDesc"].Value,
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
            FormErrorMessage = formErrorMessage,
            StatusMessage = statusMessage,
            WarningMessage = warningMessage,
            ErrorMessage = errorMessage,
            OpenImportModal = openImportModal,
            ImportPreview = importPreview,
            ImportPreviewPayloadJson = importPreviewPayloadJson,
            ImportErrorMessage = importErrorMessage,
        };
    }

    private static string? ValidateCsvUpload(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            return "Please select a non-empty .csv file.";
        }
        if (!file.FileName.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
        {
            return "Only .csv files are supported.";
        }
        if (file.Length > MaxCsvUploadBytes)
        {
            return "CSV file exceeds the 2 MB upload limit.";
        }
        return null;
    }

    private DataTableViewModel BuildReadingsTable(
        PagedApiResponse<MeterReadingListItemApiResponse> paged,
        int meterId,
        string selectedRange,
        string returnUrl)
    {
        var culture = CultureInfo.CurrentCulture;
        var rows = paged.Items.Select(r => new DataTableRowViewModel(
            r.ReadingId.ToString(CultureInfo.InvariantCulture),
            new Dictionary<string, DataTableCellViewModel>
            {
                ["readingTime"] = new(FormatIstTimestamp(r.ReadingTime)),
                ["readingValue"] = new($"{r.ReadingValue.ToString("N2", culture)} kWh"),
                ["consumption"] = new(r.Consumption.HasValue ? $"{r.Consumption.Value.ToString("N2", culture)} kWh" : "—"),
                ["source"] = new(string.IsNullOrWhiteSpace(r.Source) ? "—" : r.Source),
                ["notes"] = new(string.IsNullOrWhiteSpace(r.Notes) ? "—" : r.Notes),
            })).ToArray();

        return new DataTableViewModel
        {
            Caption = L["EndUser_RecentReadings"].Value,
            Columns =
            [
                new("readingTime", L["Zone_ReadingTimeIst"].Value),
                new("readingValue", L["EndUser_MeterReading"].Value),
                new("consumption", L["EndUser_Consumption"].Value),
                new("source", L["Zone_SourceColumn"].Value),
                new("notes", L["EndUser_Notes"].Value),
            ],
            Rows = rows,
            EmptyTitle = L["Zone_NoReadingsRecordedTitle"].Value,
            EmptyDescription = L["Zone_NoReadingsRecordedDesc"].Value,
            Pagination = BuildPagination(paged, p => Url.Action(nameof(MeterDetails), new
            {
                id = meterId,
                range = selectedRange,
                page = p,
                pageSize = paged.PageSize,
                returnUrl,
            }) ?? "#"),
        };
    }

    private ChartConfigViewModel BuildAnalyticsChartConfig(
        ChartSeriesApiResponse series,
        IReadOnlyList<ChartPointApiResponse> points)
    {
        var currentRange = ChartContextHelper.FormatDateRange(series.From, series.To);
        var prevRange = ChartContextHelper.FormatDateRange(series.PreviousFrom, series.PreviousTo);
        return new(
            "line",
            points.Select(p => p.Label).ToArray(),
            [
                new ChartDatasetViewModel(
                    currentRange is not null ? $"{L["Common_Current"].Value} ({currentRange})" : $"{L["Common_Current"].Value} ({series.Unit})",
                    points.Select(p => p.CurrentKwh).ToArray(),
                    ColorToken: "--chart-1",
                    Fill: true),
                new ChartDatasetViewModel(
                    prevRange is not null ? $"{L["Common_Previous"].Value} ({prevRange})" : $"{L["Common_Previous"].Value} ({series.Unit})",
                    points.Select(p => p.PreviousKwh).ToArray(),
                    ColorToken: "--chart-4",
                    Fill: false),
            ],
            series.Unit);
    }

    private string BuildZoneDashboardRangeSubtitle(string range, string unit) =>
        L["Zone_ChartSubtitle", L[$"Common_{range}"].Value, unit].Value;

    private static (
        ChartCardViewModel? Chart,
        string? Error,
        int EffectiveYear,
        IReadOnlyList<SelectOptionViewModel> YearOptions,
        string? SemanticsNote) BuildMeterLifecycleSection(
        ApiReadResult<MeterLifecycleAnalyticsApiResponse>? lifecycleResult,
        int fallbackYear)
    {
        if (lifecycleResult is null)
        {
            return (
                null,
                null,
                fallbackYear,
                [new SelectOptionViewModel(fallbackYear.ToString(CultureInfo.InvariantCulture), fallbackYear.ToString(CultureInfo.InvariantCulture), true)],
                null);
        }

        if (!lifecycleResult.IsSuccess || lifecycleResult.Value is null)
        {
            return (
                null,
                lifecycleResult.ErrorMessage ?? "Meter lifecycle analytics could not be loaded.",
                fallbackYear,
                [new SelectOptionViewModel(fallbackYear.ToString(CultureInfo.InvariantCulture), fallbackYear.ToString(CultureInfo.InvariantCulture), true)],
                null);
        }

        var analytics = lifecycleResult.Value;
        var years = analytics.AvailableYears is { Count: > 0 }
            ? analytics.AvailableYears
            : [analytics.Year];
        var yearOptions = years
            .Select(y => new SelectOptionViewModel(
                y.ToString(CultureInfo.InvariantCulture),
                y.ToString(CultureInfo.InvariantCulture),
                y == analytics.Year))
            .ToArray();

        if (!analytics.HasData || analytics.TotalMeters == 0)
        {
            return (null, null, analytics.Year, yearOptions, analytics.SemanticsNote);
        }

        var segments = new List<(string Label, int Count, string ColorToken)>
        {
            ("Active", analytics.ActiveMeters, "--chart-2"),
            ("Deactivated", analytics.DeactivatedMeters, "--chart-5"),
        };
        if (analytics.PendingMeters > 0)
        {
            segments.Add(("Pending", analytics.PendingMeters, "--chart-3"));
        }

        var activeSegments = segments.Where(s => s.Count > 0).ToArray();
        var breakdownParts = activeSegments.Select(s => $"{s.Count:N0} {s.Label.ToLowerInvariant()}").ToArray();

        var chart = activeSegments.Length > 0
            ? new ChartCardViewModel(
                CanvasId: "zone-meter-lifecycle-donut",
                Title: $"Meter Lifecycle Distribution ({analytics.Year})",
                Subtitle: $"{analytics.TotalMeters:N0} meters tracked in {analytics.Year} · {string.Join(" · ", breakdownParts)}",
                AccessibleDescription: $"Doughnut chart of active and deactivated meters in zone for {analytics.Year}.",
                Chart: new ChartConfigViewModel(
                    Type: "doughnut",
                    Labels: activeSegments.Select(s => s.Label).ToArray(),
                    Datasets:
                    [
                        new ChartDatasetViewModel(
                            "Meters",
                            activeSegments.Select(s => (decimal)s.Count).ToArray(),
                            PointColorTokens: activeSegments.Select(s => s.ColorToken).ToArray()),
                    ],
                    Unit: "meters",
                    ShowLegend: true))
            : null;

        return (chart, null, analytics.Year, yearOptions, analytics.SemanticsNote);
    }

    private string BuildUsageHint(ZoneDashboardApiResponse d)
    {
        if (!d.HasConsumptionData)
        {
            return L["Zone_NoConsumptionAvailable"].Value;
        }

        var culture = CultureInfo.CurrentCulture;
        var parts = new List<string>();
        if (d.UsageDeltaPercent.HasValue)
        {
            var sign = d.UsageDeltaPercent.Value >= 0 ? "+" : "";
            var vsLabel = string.IsNullOrWhiteSpace(d.ComparisonPeriodLabel) ? L["Zone_PriorPeriod"].Value : d.ComparisonPeriodLabel;
            parts.Add($"{sign}{d.UsageDeltaPercent.Value.ToString("N1", culture)}% {L["Zone_VsLabel", vsLabel].Value}");
        }

        var periodPrefix = d.IsCurrentMonthPartial ? L["Zone_Partial"].Value : L["Common_Period"].Value;
        if (!string.IsNullOrWhiteSpace(d.CurrentPeriodLabel))
        {
            parts.Add($"{periodPrefix}: {d.CurrentPeriodLabel}");
        }

        parts.Add($"{d.CurrentTotalKwh.ToString("N0", culture)} {d.Unit} {L["Common_Total"].Value.ToLower(culture)}");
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

    private IReadOnlyList<SelectOptionViewModel> BuildStatusOptions(string? selectedStatus)
    {
        var list = new List<SelectOptionViewModel>
        {
            new("", L["Meters_AllStatuses"].Value, string.IsNullOrWhiteSpace(selectedStatus)),
        };
        foreach (var s in AllowedStatuses)
        {
            var label = L[$"Status_{s}"].Value;
            list.Add(new SelectOptionViewModel(s, label, string.Equals(selectedStatus, s, StringComparison.OrdinalIgnoreCase)));
        }
        return list;
    }

    private IReadOnlyList<SelectOptionViewModel> BuildPageSizeOptions(int selectedSize)
        => AllowedPageSizes
            .Select(size => new SelectOptionViewModel(
                size.ToString(CultureInfo.InvariantCulture),
                L["Common_PerPage", size].Value,
                size == selectedSize))
            .ToArray();

    private void SetCustomerSetupDeliveryFeedback(string verb, UserMutationApiResponse saved)
    {
        if (string.Equals(saved.EmailDeliveryStatus, "Failed", StringComparison.OrdinalIgnoreCase))
        {
            var reason = string.IsNullOrWhiteSpace(saved.EmailDeliveryMessage)
                ? L["Zone_CheckSmtp"].Value
                : saved.EmailDeliveryMessage;
            TempData["ZoneUsersWarning"] = verb == "created"
                ? L["Zone_SetupEmailFailedCreated", saved.User.FullName, reason].Value
                : L["Zone_SetupEmailFailedResent", saved.User.FullName, reason].Value;
            return;
        }

        if (string.Equals(saved.EmailDeliveryStatus, "SimulatedInDevelopment", StringComparison.OrdinalIgnoreCase))
        {
            TempData["ZoneUsersStatus"] = verb == "created"
                ? L["Zone_SetupEmailSimCreated", saved.User.FullName, saved.User.Email].Value
                : L["Zone_SetupEmailSimResent", saved.User.FullName].Value;
            return;
        }

        TempData["ZoneUsersStatus"] = verb == "created"
            ? L["Zone_SetupEmailSentCreated", saved.User.FullName, saved.User.Email].Value
            : L["Zone_SetupEmailSentResent", saved.User.Email].Value;
    }

    private static (Dictionary<string, string> FieldErrors, string? FormErrorMessage) MapApiMutationErrors<T>(
        ApiReadResult<T> result,
        IReadOnlyDictionary<string, string> fieldMap,
        IReadOnlyDictionary<string, string> conflictFieldMap,
        string fallbackMessage)
    {
        var errors = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        if (result.ValidationErrors is { Count: > 0 })
        {
            foreach (var (rawField, messages) in result.ValidationErrors)
            {
                var first = messages?.FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
                if (first is null) continue;
                if (fieldMap.TryGetValue(rawField, out var mappedField))
                {
                    errors[mappedField] = first;
                }
            }
        }

        if (errors.Count == 0 &&
            !string.IsNullOrWhiteSpace(result.ErrorCode) &&
            conflictFieldMap.TryGetValue(result.ErrorCode, out var conflictField))
        {
            errors[conflictField] = result.ErrorMessage ?? fallbackMessage;
        }

        var banner = errors.Count == 0
            ? (result.ErrorMessage ?? fallbackMessage)
            : null;

        return (errors, banner);
    }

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

    private ApiReadResult<UserApiResponse> LoadIdentity(string activeKey)
    {
        var authUser = currentUserAccessor.GetCurrentUser();
        var user = currentUserAccessor.ToUserApiResponse();
        var identityResult = user is not null
            ? ApiReadResult<UserApiResponse>.Success(user)
            : ApiReadResult<UserApiResponse>.Failure("Authenticated user session is unavailable.", StatusCodes.Status401Unauthorized);

        var navigation = RoleNavigationCatalog.Create(authUser, activeKey);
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
        return ist.ToString("dd MMM yyyy HH:mm", CultureInfo.CurrentCulture);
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
