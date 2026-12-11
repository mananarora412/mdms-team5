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

[Authorize(Policy = MdmsPolicies.ConsumerOnly)]
public sealed class EndUserController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor,
    EnterpriseFormatting enterpriseFormatting,
    IStringLocalizer<SharedResource> L) : Controller
{
    private const string DefaultDashboardTimeRange = "Week";
    private const int BillsPageSize = 6;
    private const int HistoryPageSize = 8;
    private const int DefaultListPageSize = 10;

    [HttpGet("/user/dashboard")]
    public async Task<IActionResult> Dashboard(
        string? timeRange = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = L["Nav_Dashboard"].Value;
        var selectedTimeRange = NormalizeDashboardTimeRange(timeRange);

        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Challenge();
        }

        var dashboardTask = apiClient.GetEndUserDashboardAsync(currentUser.UserId, cancellationToken);
        var chartTask = apiClient.GetConsumptionAnalyticsAsync("user", currentUser.UserId, timeRange: selectedTimeRange, cancellationToken: cancellationToken);
        var unreadTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);
        await Task.WhenAll(dashboardTask, chartTask, unreadTask);

        var navigation = RoleNavigationCatalog.Create(authUser, "dashboard");
        var unreadResult = await unreadTask;
        if (unreadResult.IsSuccess && unreadResult.Value is not null)
        {
            navigation = RoleNavigationCatalog.WithUnreadCount(navigation, unreadResult.Value.UnreadCount);
        }
        ViewData["RoleNavigation"] = navigation;

        var dashboardResult = await dashboardTask;
        var chartResult = await chartTask;

        if (!dashboardResult.IsSuccess || dashboardResult.Value is null)
        {
            return View(new EndUserDashboardViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                ZoneId = currentUser.ZoneId,
                SelectedTimeRange = selectedTimeRange,
                ChartCard = BuildDashboardChartCard(selectedTimeRange, chartResult.Value),
                ConsumptionChart = MapChartSeries(chartResult.Value),
                ErrorMessage = dashboardResult.ErrorMessage ?? L["EndUser_DashboardLoadError"].Value,
                ChartErrorMessage = chartResult.IsSuccess ? null : chartResult.ErrorMessage,
                Navigation = navigation,
            });
        }

        return View(MapDashboardViewModel(
            dashboardResult.Value,
            chartResult.Value,
            chartResult.IsSuccess ? null : chartResult.ErrorMessage,
            selectedTimeRange,
            navigation));
    }

    [HttpGet("/user/dashboard/live")]
    public async Task<IActionResult> DashboardLive(
        string? timeRange = null,
        CancellationToken cancellationToken = default)
    {
        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Unauthorized();
        }

        var selectedTimeRange = NormalizeDashboardTimeRange(timeRange);
        var dashboardTask = apiClient.GetEndUserDashboardAsync(currentUser.UserId, cancellationToken);
        var chartTask = apiClient.GetConsumptionAnalyticsAsync("user", currentUser.UserId, timeRange: selectedTimeRange, cancellationToken: cancellationToken);
        var unreadTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);
        await Task.WhenAll(dashboardTask, chartTask, unreadTask);

        if (!dashboardTask.Result.IsSuccess || dashboardTask.Result.Value is null)
        {
            return StatusCode(
                dashboardTask.Result.StatusCode ?? StatusCodes.Status502BadGateway,
                new { message = dashboardTask.Result.ErrorMessage ?? L["EndUser_DashboardLoadError"].Value });
        }

        var vm = MapDashboardViewModel(
            dashboardTask.Result.Value,
            chartTask.Result.Value,
            chartTask.Result.IsSuccess ? null : chartTask.Result.ErrorMessage,
            selectedTimeRange,
            null);

        var sourceMeterText = (vm.SourceMeterNumber ?? L["EndUser_NoMeterAssigned"].Value)
            + (vm.MeterCount > 1 ? $" {L["EndUser_MoreMetersCount", vm.MeterCount - 1].Value}" : "");

        return Json(new
        {
            lastSyncedLabel = L["EndUser_LastSynced", vm.LastSyncedLabel].Value,
            sourceMeterText,
            lastReadingSource = !string.IsNullOrWhiteSpace(vm.LastReadingSource)
                ? L["EndUser_SourceLabel", vm.LastReadingSource].Value
                : null,
            unreadCount = unreadTask.Result.IsSuccess && unreadTask.Result.Value is not null
                ? unreadTask.Result.Value.UnreadCount
                : (int?)null,
            summaryCards = vm.SummaryCards.Select(c => new
            {
                label = c.Label,
                value = c.Value,
                hint = c.Hint,
                url = c.Url,
            }),
            chart = vm.ConsumptionChart,
        });
    }

    [HttpGet("/user/dashboard/consumption")]
    public async Task<IActionResult> ConsumptionSeries(
        string? timeRange = null,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is not int userId)
        {
            return Unauthorized();
        }

        var normalizedRange = NormalizeDashboardTimeRange(timeRange);
        var result = await apiClient.GetConsumptionAnalyticsAsync("user", userId, timeRange: normalizedRange, cancellationToken: cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = result.ErrorMessage ?? L["EndUser_ChartLoadError"].Value });
        }

        return Json(MapChartSeries(result.Value));
    }

    [HttpGet("/user/bills")]
    public async Task<IActionResult> Bills(
        string? tab = null,
        string? status = null,
        int page = 1,
        string? sortBy = null,
        string? sortDir = null,
        string? historyStatus = null,
        string? historyProvider = null,
        string? search = null,
        int historyPage = 1,
        string? historySortBy = null,
        string? historySortDir = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = L["Pages_BillsPayments"].Value;

        var activeTab = NormalizeBillsTab(tab);
        var normalizedStatus = NormalizeBillStatus(status);
        var normalizedSortBy = NormalizeBillSortBy(sortBy);
        var normalizedSortDir = NormalizeSortDir(sortDir);
        var currentPage = Math.Max(1, page);

        var normalizedHistoryStatus = NormalizeHistoryStatus(historyStatus);
        var normalizedHistoryProvider = NormalizeHistoryProvider(historyProvider);
        var normalizedHistorySearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var normalizedHistorySortBy = NormalizeHistorySortBy(historySortBy);
        var normalizedHistorySortDir = NormalizeSortDir(historySortDir);
        var currentHistoryPage = Math.Max(1, historyPage);

        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Challenge();
        }

        var navigation = await BuildNavigationAsync(authUser, "bills", cancellationToken);
        ViewData["RoleNavigation"] = navigation;

        var header = new PageHeaderViewModel(
            Title: L["Pages_BillsPayments"].Value,
            Subtitle: L["EndUser_BillsSubtitleForCustomer", currentUser.FullName].Value,
            Eyebrow: L["Role_EndUser"].Value,
            ActionLabel: L["Common_BackToDashboard"].Value,
            ActionUrl: Url.Action("Dashboard", "EndUser"));

        var tabs = new TabsViewModel(
            Label: L["Pages_BillsPayments"].Value,
            Tabs:
            [
                new TabItemViewModel(
                    Key: "bills",
                    Label: L["EndUser_TabBills"].Value,
                    Url: Url.Action("Bills", "EndUser") ?? "/user/bills",
                    IsActive: activeTab == "bills"),
                new TabItemViewModel(
                    Key: "history",
                    Label: L["EndUser_TabPaymentHistory"].Value,
                    Url: Url.Action("Bills", "EndUser", new { tab = "history" }) ?? "/user/bills?tab=history",
                    IsActive: activeTab == "history",
                    PermissionKey: "payments.history.view"),
            ]);

        var culture = CultureInfo.CurrentCulture;

        if (activeTab == "history")
        {
            if (authUser.EffectivePermissions?.GetValueOrDefault("payments.history.view") != true)
            {
                return View(new EndUserBillsViewModel
                {
                    UserId = currentUser.UserId,
                    CustomerName = currentUser.FullName,
                    CustomerEmail = currentUser.Email,
                    ActiveTab = activeTab,
                    Tabs = tabs,
                    Header = header,
                    SelectedStatus = normalizedStatus,
                    SortBy = normalizedSortBy,
                    SortDir = normalizedSortDir,
                    Page = currentPage,
                    HistoryPermissionDenied = true,
                    Navigation = navigation,
                });
            }

            var paymentsResult = await apiClient.GetPaymentsPagedAsync(
                new PaymentPagedApiQuery
                {
                    UserId = currentUser.UserId,
                    Page = currentHistoryPage,
                    PageSize = HistoryPageSize,
                    Status = normalizedHistoryStatus == "All" ? null : normalizedHistoryStatus,
                    Provider = normalizedHistoryProvider == "All" ? null : normalizedHistoryProvider,
                    Search = normalizedHistorySearch,
                    SortBy = normalizedHistorySortBy,
                    SortDir = normalizedHistorySortDir,
                },
                cancellationToken);

            var pagedPayments = paymentsResult.Value;
            var historyError = paymentsResult.IsSuccess ? null : paymentsResult.ErrorMessage;

            if (historyError is not null || pagedPayments is null)
            {
                return View(new EndUserBillsViewModel
                {
                    UserId = currentUser.UserId,
                    CustomerName = currentUser.FullName,
                    CustomerEmail = currentUser.Email,
                    ActiveTab = activeTab,
                    Tabs = tabs,
                    SelectedStatus = normalizedStatus,
                    SortBy = normalizedSortBy,
                    SortDir = normalizedSortDir,
                    Page = currentPage,
                    PageSize = BillsPageSize,
                    Header = header,
                    StatusOptions = BuildBillStatusOptions(normalizedStatus),
                    HistoryStatus = normalizedHistoryStatus,
                    HistoryProvider = normalizedHistoryProvider,
                    HistorySearch = normalizedHistorySearch,
                    HistorySortBy = normalizedHistorySortBy,
                    HistorySortDir = normalizedHistorySortDir,
                    HistoryPage = currentHistoryPage,
                    HistoryPageSize = HistoryPageSize,
                    HistoryStatusOptions = BuildHistoryStatusOptions(normalizedHistoryStatus),
                    HistoryProviderOptions = BuildHistoryProviderOptions(normalizedHistoryProvider),
                    HistoryErrorMessage = historyError ?? L["EndUser_PaymentsLoadError"].Value,
                    Navigation = navigation,
                });
            }

            var historyColumns = BuildHistoryColumns(
                normalizedHistoryStatus,
                normalizedHistoryProvider,
                normalizedHistorySearch,
                normalizedHistorySortBy,
                normalizedHistorySortDir);
            var historyRows = MapPaymentHistoryRows(pagedPayments.Items, culture);
            var historyPagination = BuildHistoryPagination(
                normalizedHistoryStatus,
                normalizedHistoryProvider,
                normalizedHistorySearch,
                normalizedHistorySortBy,
                normalizedHistorySortDir,
                pagedPayments);

            return View(new EndUserBillsViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                CustomerEmail = currentUser.Email,
                ActiveTab = activeTab,
                Tabs = tabs,
                SelectedStatus = normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = currentPage,
                PageSize = BillsPageSize,
                Header = header,
                StatusOptions = BuildBillStatusOptions(normalizedStatus),
                HistoryStatus = normalizedHistoryStatus,
                HistoryProvider = normalizedHistoryProvider,
                HistorySearch = normalizedHistorySearch,
                HistorySortBy = normalizedHistorySortBy,
                HistorySortDir = normalizedHistorySortDir,
                HistoryPage = pagedPayments.Page,
                HistoryPageSize = pagedPayments.PageSize,
                HistoryTotalCount = pagedPayments.TotalCount,
                HistoryTotalPages = pagedPayments.TotalPages,
                HistoryStatusOptions = BuildHistoryStatusOptions(normalizedHistoryStatus),
                HistoryProviderOptions = BuildHistoryProviderOptions(normalizedHistoryProvider),
                HistoryColumns = historyColumns,
                HistoryRows = historyRows,
                HistoryPagination = historyPagination,
                Navigation = navigation,
            });
        }

        var billsResult = await apiClient.GetBillsPagedAsync(
            new BillPagedApiQuery
            {
                UserId = currentUser.UserId,
                Page = currentPage,
                PageSize = BillsPageSize,
                Status = normalizedStatus == "All" ? null : normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
            },
            cancellationToken);

        var pagedBills = billsResult.Value;
        var billsError = billsResult.IsSuccess ? null : billsResult.ErrorMessage;

        if (billsError is not null || pagedBills is null)
        {
            return View(new EndUserBillsViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                CustomerEmail = currentUser.Email,
                ActiveTab = activeTab,
                Tabs = tabs,
                SelectedStatus = normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = currentPage,
                PageSize = BillsPageSize,
                Header = header,
                StatusOptions = BuildBillStatusOptions(normalizedStatus),
                ErrorMessage = billsError ?? L["EndUser_BillsLoadError"].Value,
                Navigation = navigation,
            });
        }

        var columns = BuildBillColumns(normalizedStatus, normalizedSortBy, normalizedSortDir);
        var rows = MapBillRows(pagedBills.Items, culture);

        var pagination = BuildBillsPagination(
            normalizedStatus,
            normalizedSortBy,
            normalizedSortDir,
            pagedBills);

        return View(new EndUserBillsViewModel
        {
            UserId = currentUser.UserId,
            CustomerName = currentUser.FullName,
            CustomerEmail = currentUser.Email,
            ActiveTab = activeTab,
            Tabs = tabs,
            SelectedStatus = normalizedStatus,
            SortBy = normalizedSortBy,
            SortDir = normalizedSortDir,
            Page = pagedBills.Page,
            PageSize = pagedBills.PageSize,
            TotalCount = pagedBills.TotalCount,
            TotalPages = pagedBills.TotalPages,
            Header = header,
            StatusOptions = BuildBillStatusOptions(normalizedStatus),
            Columns = columns,
            Rows = rows,
            Pagination = pagination,
            Navigation = navigation,
        });
    }

    [HttpGet("/user/bills/live")]
    public async Task<IActionResult> BillsLive(
        string? tab = null,
        string? status = null,
        int page = 1,
        string? sortBy = null,
        string? sortDir = null,
        string? historyStatus = null,
        string? historyProvider = null,
        string? search = null,
        int historyPage = 1,
        string? historySortBy = null,
        string? historySortDir = null,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is not int userId)
        {
            return Unauthorized();
        }

        var activeTab = NormalizeBillsTab(tab);
        if (activeTab == "history" &&
            currentUserAccessor.GetCurrentUser()?.EffectivePermissions?.GetValueOrDefault("payments.history.view") != true)
        {
            return Forbid();
        }
        var culture = CultureInfo.CurrentCulture;

        if (activeTab == "history")
        {
            var normalizedHistoryStatus = NormalizeHistoryStatus(historyStatus);
            var normalizedHistoryProvider = NormalizeHistoryProvider(historyProvider);
            var normalizedHistorySearch = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
            var normalizedHistorySortBy = NormalizeHistorySortBy(historySortBy);
            var normalizedHistorySortDir = NormalizeSortDir(historySortDir);
            var currentHistoryPage = Math.Max(1, historyPage);

            var paymentsTask = apiClient.GetPaymentsPagedAsync(
                new PaymentPagedApiQuery
                {
                    UserId = userId,
                    Page = currentHistoryPage,
                    PageSize = HistoryPageSize,
                    Status = normalizedHistoryStatus == "All" ? null : normalizedHistoryStatus,
                    Provider = normalizedHistoryProvider == "All" ? null : normalizedHistoryProvider,
                    Search = normalizedHistorySearch,
                    SortBy = normalizedHistorySortBy,
                    SortDir = normalizedHistorySortDir,
                },
                cancellationToken);
            var unreadHistoryTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);
            await Task.WhenAll(paymentsTask, unreadHistoryTask);

            if (!paymentsTask.Result.IsSuccess || paymentsTask.Result.Value is null)
            {
                return StatusCode(
                    paymentsTask.Result.StatusCode ?? StatusCodes.Status502BadGateway,
                    new { message = paymentsTask.Result.ErrorMessage ?? L["EndUser_PaymentsLoadError"].Value });
            }

            var pagedPayments = paymentsTask.Result.Value;
            var historyRows = MapPaymentHistoryRows(pagedPayments.Items, culture);

            return Json(new
            {
                tab = "history",
                totalCount = pagedPayments.TotalCount,
                totalCountLabel = pagedPayments.TotalCount == 1
                    ? L["EndUser_PaymentCountOne", pagedPayments.TotalCount].Value
                    : L["EndUser_PaymentCountOther", pagedPayments.TotalCount].Value,
                unreadCount = unreadHistoryTask.Result.IsSuccess && unreadHistoryTask.Result.Value is not null
                    ? unreadHistoryTask.Result.Value.UnreadCount
                    : (int?)null,
                historyRows = historyRows.Select(r => new
                {
                    paymentTransactionId = r.PaymentTransactionId,
                    billId = r.BillId,
                    timestampLabel = r.TimestampLabel,
                    billingMonthLabel = r.BillingMonthLabel,
                    meterNumberLabel = r.MeterNumberLabel,
                    provider = r.Provider,
                    paymentMethodLabel = r.PaymentMethodLabel,
                    amountLabel = r.AmountLabel,
                    statusValue = r.Status.Label,
                    statusVariant = r.Status.Variant,
                    statusLabel = ResolvePaymentStatusLabel(r.Status.Label),
                    isSucceeded = r.IsSucceeded,
                    referenceLabel = r.ReferenceLabel,
                    failureReason = r.FailureReason,
                    viewBillUrl = r.ViewBillUrl,
                    receiptDownloadUrl = r.ReceiptDownloadUrl,
                }),
            });
        }

        var normalizedStatus = NormalizeBillStatus(status);
        var normalizedSortBy = NormalizeBillSortBy(sortBy);
        var normalizedSortDir = NormalizeSortDir(sortDir);
        var currentPage = Math.Max(1, page);

        var billsTask = apiClient.GetBillsPagedAsync(
            new BillPagedApiQuery
            {
                UserId = userId,
                Page = currentPage,
                PageSize = BillsPageSize,
                Status = normalizedStatus == "All" ? null : normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
            },
            cancellationToken);
        var unreadTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);
        await Task.WhenAll(billsTask, unreadTask);

        if (!billsTask.Result.IsSuccess || billsTask.Result.Value is null)
        {
            return StatusCode(
                billsTask.Result.StatusCode ?? StatusCodes.Status502BadGateway,
                new { message = billsTask.Result.ErrorMessage ?? L["EndUser_BillsLoadError"].Value });
        }

        var paged = billsTask.Result.Value;
        var rows = MapBillRows(paged.Items, culture);

        return Json(new
        {
            tab = "bills",
            totalCount = paged.TotalCount,
            totalCountLabel = paged.TotalCount == 1
                ? L["EndUser_BillCountOne", paged.TotalCount].Value
                : L["EndUser_BillCountOther", paged.TotalCount].Value,
            unreadCount = unreadTask.Result.IsSuccess && unreadTask.Result.Value is not null
                ? unreadTask.Result.Value.UnreadCount
                : (int?)null,
            rows = rows.Select(r => new
            {
                billId = r.BillId,
                billingMonthLabel = r.BillingMonthLabel,
                meterNumberLabel = r.MeterNumberLabel,
                unitsLabel = r.UnitsLabel,
                amountLabel = r.AmountLabel,
                lateFeeLabel = r.LateFeeLabel,
                dueDateLabel = r.DueDateLabel,
                statusValue = r.Status.Label,
                statusVariant = r.Status.Variant,
                statusLabel = L[$"Status_{r.Status.Label}"].Value,
                isPayable = r.IsPayable,
                viewUrl = r.ViewUrl,
                currency = r.Currency,
                totalAmountValue = r.TotalAmountValue,
                lateFeeValue = r.LateFeeValue,
            }),
        });
    }

    [HttpGet("/user/bills/{billId:int}")]
    public async Task<IActionResult> BillDetails(
        int billId,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = L["EndUser_BillDetailsTitle"].Value;

        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Challenge();
        }

        var billResult = billId > 0
            ? await apiClient.GetBillDetailsAsync(billId, currentUser.UserId, cancellationToken: cancellationToken)
            : ApiReadResult<BillDetailApiResponse>.Failure(L["EndUser_BillNotFoundMessage"].Value, StatusCodes.Status404NotFound);
        var billPaymentsTask = billId > 0
            ? apiClient.GetPaymentsPagedAsync(
                new PaymentPagedApiQuery
                {
                    UserId = currentUser.UserId,
                    BillId = billId,
                    Page = 1,
                    PageSize = 10,
                    SortBy = "createdAtUtc",
                    SortDir = "desc",
                },
                cancellationToken)
            : Task.FromResult(ApiReadResult<PagedApiResponse<PaymentTransactionApiResponse>>.Failure("Invalid bill"));

        var navigation = await BuildNavigationAsync(authUser, "bills", cancellationToken);
        await billPaymentsTask;
        ViewData["RoleNavigation"] = navigation;

        var backUrl = Url.Action("Bills", "EndUser") ?? "/user/bills";

        if (!string.Equals(currentUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(new EndUserBillDetailsViewModel
            {
                UserId = currentUser.UserId,
                BillId = billId,
                BackToBillsUrl = backUrl,
                ErrorMessage = L["EndUser_BillDetailsConsumerOnly"].Value,
                Navigation = navigation,
            });
        }

        if (!billResult.IsSuccess || billResult.Value is null)
        {
            var notFound = billId <= 0 ||
                billResult.StatusCode == StatusCodes.Status404NotFound ||
                (billResult.ErrorMessage?.Contains("not found", StringComparison.OrdinalIgnoreCase) ?? false);

            return View(new EndUserBillDetailsViewModel
            {
                UserId = currentUser.UserId,
                BillId = billId,
                BackToBillsUrl = backUrl,
                IsNotFound = notFound,
                ErrorMessage = notFound ? null : (billResult.ErrorMessage ?? L["EndUser_BillDetailsLoadError"].Value),
                Navigation = navigation,
            });
        }

        var culture = CultureInfo.CurrentCulture;
        var detail = billResult.Value;
        var dailyCostSubtotal = detail.BillDays.Sum(d => d.Cost);
        var dailyConsumptionSubtotal = detail.BillDays.Sum(d => d.Consumption);
        var billDays = detail.BillDays
            .Select(day => new EndUserBillDayRowViewModel(
                BillDayId: day.BillDayId,
                ReadingDateLabel: day.ReadingDate.ToString("dd MMM yyyy", culture),
                MeterReadingLabel: $"{day.MeterReading.ToString("N2", culture)} kWh",
                ConsumptionLabel: $"{day.Consumption.ToString("N2", culture)} kWh",
                CostLabel: FormatCurrency(day.Cost, detail.Currency)))
            .ToArray();

        var metersDisplay = detail.MeterNumbers.Count > 0
            ? detail.MeterNumbers
            : (!string.IsNullOrWhiteSpace(detail.MeterNumber) ? [detail.MeterNumber] : Array.Empty<string>());

        var billingPeriodLabel = detail.BillingPeriodStart.HasValue && detail.BillingPeriodEnd.HasValue
            ? $"{detail.BillingPeriodStart.Value.ToString("dd MMM yyyy", culture)} – {detail.BillingPeriodEnd.Value.ToString("dd MMM yyyy", culture)}"
            : detail.BillingMonth.ToString("MMMM yyyy", culture);

        var hasChargeBreakdown = detail.EnergyCharge.HasValue
            || detail.FixedCharge.HasValue
            || detail.TaxAmount.HasValue
            || detail.LateFee.HasValue;

        var currency = string.IsNullOrWhiteSpace(detail.Currency) ? "INR" : detail.Currency;
        var billPayments = billPaymentsTask.Result.IsSuccess && billPaymentsTask.Result.Value is not null
            ? MapPaymentHistoryRows(billPaymentsTask.Result.Value.Items, culture)
            : [];

        return View(new EndUserBillDetailsViewModel
        {
            UserId = currentUser.UserId,
            BillId = detail.BillId,
            CustomerName = detail.CustomerName,
            CustomerEmail = detail.CustomerEmail,
            CustomerPhone = detail.CustomerPhone,
            ZoneName = detail.ZoneName,
            BillingMonthLabel = detail.BillingMonth.ToString("MMMM yyyy", culture),
            BillingPeriodLabel = billingPeriodLabel,
            TariffModeLabel = string.IsNullOrWhiteSpace(detail.TariffMode) ? "—" : detail.TariffMode,
            TotalAmountLabel = FormatCurrency(detail.TotalAmount, currency),
            TotalAmountValue = detail.TotalAmount,
            LateFeeValue = detail.LateFee,
            Currency = currency,
            IsPayable = !string.Equals(detail.Status, "Paid", StringComparison.OrdinalIgnoreCase),
            DailyCostSubtotalLabel = FormatCurrency(dailyCostSubtotal, currency),
            DailyConsumptionSubtotalLabel = $"{dailyConsumptionSubtotal.ToString("N2", culture)} kWh",
            TotalConsumptionLabel = $"{detail.TotalConsumptionKwh.ToString("N2", culture)} kWh",
            HasChargeBreakdown = hasChargeBreakdown,
            EnergyChargeLabel = detail.EnergyCharge is decimal ec ? FormatCurrency(ec, currency) : "—",
            FixedChargeLabel = detail.FixedCharge is decimal fc ? FormatCurrency(fc, currency) : "—",
            TaxAmountLabel = detail.TaxAmount is decimal tx ? FormatCurrency(tx, currency) : "—",
            LateFeeLabel = detail.LateFee is decimal lf ? FormatCurrency(lf, currency) : "—",
            HasLateFee = detail.LateFee is > 0m,
            DueDateLabel = detail.DueDate.ToString("dd MMM yyyy", culture),
            PaidOnLabel = detail.PaidOn is DateOnly paidOn ? paidOn.ToString("dd MMM yyyy", culture) : null,
            Status = new StatusBadgeViewModel(detail.Status),
            MeterNumbers = metersDisplay,
            BillDays = billDays,
            BillPayments = billPayments,
            BackToBillsUrl = backUrl,
            PaymentHistoryUrl = Url.Action("Bills", "EndUser", new { tab = "history" }) ?? "/user/bills?tab=history",
            Navigation = navigation,
        });
    }

    [HttpGet("/user/bills/{billId:int}/live")]
    public async Task<IActionResult> BillDetailsLive(
        int billId,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is not int userId)
        {
            return Unauthorized();
        }

        if (billId <= 0)
        {
            return NotFound();
        }

        var billTask = apiClient.GetBillDetailsAsync(billId, userId, cancellationToken: cancellationToken);
        var paymentsTask = apiClient.GetPaymentsPagedAsync(
            new PaymentPagedApiQuery
            {
                UserId = userId,
                BillId = billId,
                Page = 1,
                PageSize = 10,
                SortBy = "createdAtUtc",
                SortDir = "desc",
            },
            cancellationToken);
        await Task.WhenAll(billTask, paymentsTask);

        var billResult = billTask.Result;
        if (!billResult.IsSuccess || billResult.Value is null)
        {
            return StatusCode(billResult.StatusCode ?? StatusCodes.Status404NotFound);
        }

        var culture = CultureInfo.CurrentCulture;
        var detail = billResult.Value;
        var currency = string.IsNullOrWhiteSpace(detail.Currency) ? "INR" : detail.Currency;
        var billPayments = paymentsTask.Result.IsSuccess && paymentsTask.Result.Value is not null
            ? MapPaymentHistoryRows(paymentsTask.Result.Value.Items, culture)
            : [];

        return Json(new
        {
            statusValue = detail.Status,
            statusVariant = new StatusBadgeViewModel(detail.Status).Variant,
            statusLabel = L[$"Status_{detail.Status}"].Value,
            isPayable = !string.Equals(detail.Status, "Paid", StringComparison.OrdinalIgnoreCase),
            paidOnLabel = detail.PaidOn is DateOnly paidOn ? paidOn.ToString("dd MMM yyyy", culture) : null,
            totalAmountLabel = FormatCurrency(detail.TotalAmount, currency),
            totalAmountValue = detail.TotalAmount,
            lateFeeValue = detail.LateFee,
            currency,
            energyChargeLabel = detail.EnergyCharge is decimal ec ? FormatCurrency(ec, currency) : "—",
            fixedChargeLabel = detail.FixedCharge is decimal fc ? FormatCurrency(fc, currency) : "—",
            taxAmountLabel = detail.TaxAmount is decimal tx ? FormatCurrency(tx, currency) : "—",
            lateFeeLabel = detail.LateFee is decimal lf ? FormatCurrency(lf, currency) : "—",
            hasLateFee = detail.LateFee is > 0m,
            billPayments = billPayments.Select(p => new
            {
                paymentTransactionId = p.PaymentTransactionId,
                timestampLabel = p.TimestampLabel,
                provider = p.Provider,
                paymentMethodLabel = p.PaymentMethodLabel,
                amountLabel = p.AmountLabel,
                statusValue = p.Status.Label,
                statusVariant = p.Status.Variant,
                statusLabel = ResolvePaymentStatusLabel(p.Status.Label),
                isSucceeded = p.IsSucceeded,
                referenceLabel = p.ReferenceLabel,
                failureReason = p.FailureReason,
                receiptDownloadUrl = p.ReceiptDownloadUrl,
            }),
        });
    }

    [HttpPost("/user/bills/{billId:int}/pay/order")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CreatePaymentOrder(
        int billId,
        [FromBody] CreatePaymentOrderApiRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Unauthorized();
        }

        if (billId <= 0)
        {
            return NotFound(new { message = L["EndUser_BillNotFoundMessage"].Value });
        }

        var result = await apiClient.CreatePaymentOrderAsync(
            billId,
            request ?? new CreatePaymentOrderApiRequest(),
            cancellationToken);

        return result.IsSuccess && result.Value is not null
            ? Json(result.Value)
            : ApiErrorJsonResult(result, L["EndUser_PaymentsLoadError"].Value);
    }

    [HttpPost("/user/bills/{billId:int}/pay/mock")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ExecuteMockPayment(
        int billId,
        [FromBody] ExecuteMockPaymentApiRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Unauthorized();
        }

        if (billId <= 0 || request is null)
        {
            return BadRequest(new { message = "Invalid payment request." });
        }

        var result = await apiClient.ExecuteMockPaymentAsync(billId, request, cancellationToken);
        return result.IsSuccess && result.Value is not null
            ? Json(result.Value)
            : ApiErrorJsonResult(result, L["EndUser_PaymentsLoadError"].Value);
    }

    [HttpPost("/user/payments/razorpay/verify")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VerifyRazorpayPayment(
        [FromBody] VerifyRazorpayPaymentApiRequest? request,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Unauthorized();
        }

        if (request is null)
        {
            return BadRequest(new { message = "Invalid verification request." });
        }

        var result = await apiClient.VerifyRazorpayPaymentAsync(request, cancellationToken);
        return result.IsSuccess && result.Value is not null
            ? Json(result.Value)
            : ApiErrorJsonResult(result, L["EndUser_PaymentsLoadError"].Value);
    }

    [HttpGet("/user/bills/{billId:int}/payment-status")]
    public async Task<IActionResult> GetBillPaymentStatus(
        int billId,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is not int userId)
        {
            return Unauthorized();
        }

        if (billId <= 0)
        {
            return NotFound();
        }

        var billTask = apiClient.GetBillDetailsAsync(billId, userId, cancellationToken: cancellationToken);
        var paymentsTask = apiClient.GetPaymentsPagedAsync(
            new PaymentPagedApiQuery
            {
                UserId = userId,
                BillId = billId,
                Page = 1,
                PageSize = 10,
                SortBy = "createdAtUtc",
                SortDir = "desc",
            },
            cancellationToken);
        await Task.WhenAll(billTask, paymentsTask);

        if (!billTask.Result.IsSuccess || billTask.Result.Value is null)
        {
            return ApiErrorJsonResult(billTask.Result, L["EndUser_BillDetailsLoadError"].Value);
        }

        var billDetail = billTask.Result.Value;
        var transactions = paymentsTask.Result.IsSuccess && paymentsTask.Result.Value is not null
            ? paymentsTask.Result.Value.Items
            : [];

        return Json(new
        {
            billId = billDetail.BillId,
            billStatus = billDetail.Status,
            totalAmount = billDetail.TotalAmount,
            lateFee = billDetail.LateFee,
            currency = billDetail.Currency,
            transactions,
        });
    }

    [HttpGet("/user/payments/{paymentTransactionId:long}/receipt/metadata")]
    public async Task<IActionResult> GetPaymentReceiptMetadata(
        long paymentTransactionId,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Unauthorized();
        }

        var result = await apiClient.GetPaymentReceiptMetadataAsync(paymentTransactionId, cancellationToken);
        return result.IsSuccess && result.Value is not null
            ? Json(result.Value)
            : ApiErrorJsonResult(result, L["EndUser_PaymentsLoadError"].Value);
    }

    [HttpGet("/user/payments/{paymentTransactionId:long}/receipt")]
    public async Task<IActionResult> DownloadPaymentReceiptPdf(
        long paymentTransactionId,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Challenge();
        }

        if (paymentTransactionId <= 0)
        {
            return NotFound();
        }

        var result = await apiClient.DownloadPaymentReceiptPdfAsync(paymentTransactionId, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return result.StatusCode switch
            {
                StatusCodes.Status401Unauthorized => Challenge(),
                StatusCodes.Status403Forbidden => Forbid(),
                StatusCodes.Status404NotFound => NotFound(),
                _ => StatusCode(
                    result.StatusCode ?? StatusCodes.Status502BadGateway,
                    result.ErrorMessage ?? "Payment receipt PDF could not be downloaded."),
            };
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet("/user/bills/{billId:int}/pdf")]
    public async Task<IActionResult> DownloadBillPdf(
        int billId,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Challenge();
        }

        if (billId <= 0)
        {
            return NotFound();
        }

        var result = await apiClient.DownloadBillPdfAsync(billId, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return result.StatusCode switch
            {
                StatusCodes.Status401Unauthorized => Challenge(),
                StatusCodes.Status403Forbidden => Forbid(),
                StatusCodes.Status404NotFound => NotFound(),
                _ => StatusCode(
                    result.StatusCode ?? StatusCodes.Status502BadGateway,
                    result.ErrorMessage ?? "Bill PDF could not be downloaded."),
            };
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet("/user/meter-data")]
    public async Task<IActionResult> MeterData(
        int? meterId = null,
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = L["Nav_MeterData"].Value;

        var selectedRange = NormalizeMeterDataTimeRange(timeRange);
        var currentPage = Math.Max(1, page);

        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Challenge();
        }

        var metersResult = await apiClient.GetMetersPagedAsync(
            new MeterPagedApiQuery
            {
                UserId = currentUser.UserId,
                Page = 1,
                PageSize = 100,
            },
            cancellationToken);
        var ownedMeters = metersResult.Value?.Items ?? [];

        var navigation = await BuildNavigationAsync(authUser, "meter-data", cancellationToken);
        ViewData["RoleNavigation"] = navigation;

        var header = new PageHeaderViewModel(
            Title: L["Nav_MeterData"].Value,
            Subtitle: L["EndUser_MeterDataSubtitle", currentUser.FullName].Value,
            Eyebrow: L["Role_EndUser"].Value,
            ActionLabel: L["Common_BackToDashboard"].Value,
            ActionUrl: Url.Action("Dashboard", "EndUser"));

        if (!string.Equals(currentUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(BuildMeterDataErrorModel(
                selectedRange,
                from,
                to,
                L["EndUser_MeterDataConsumerOnly"].Value,
                currentUser.UserId,
                navigation,
                header));
        }

        var selectedMeterId = meterId is > 0 ? meterId : null;
        if (selectedMeterId.HasValue && ownedMeters.All(m => m.MeterId != selectedMeterId.Value))
        {
            return View(new EndUserMeterDataViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                SelectedMeterId = selectedMeterId,
                SelectedTimeRange = selectedRange,
                FromDate = from,
                ToDate = to,
                Header = header,
                MeterOptions = BuildMeterOptions(ownedMeters, null),
                ShowMeterColumn = ownedMeters.Count > 1,
                ChartCard = BuildMeterDataChartCard(selectedRange, null),
                ResetUrl = BuildMeterDataUrl(null, selectedRange, null, null, 1),
                ErrorMessage = L["EndUser_MeterNotFoundForAccount"].Value,
                Navigation = navigation,
            });
        }

        string? dateRangeError = null;
        if (from.HasValue != to.HasValue)
        {
            dateRangeError = L["EndUser_DateRangeBothRequired"].Value;
        }
        else if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            dateRangeError = L["EndUser_DateRangeOrder"].Value;
        }

        var meterOptions = BuildMeterOptions(ownedMeters, selectedMeterId);
        var showMeterColumn = !selectedMeterId.HasValue && ownedMeters.Count > 1;
        var resetUrl = BuildMeterDataUrl(null, selectedRange, null, null, 1);

        if (dateRangeError is not null)
        {
            return View(new EndUserMeterDataViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                SelectedMeterId = selectedMeterId,
                SelectedTimeRange = selectedRange,
                FromDate = from,
                ToDate = to,
                DateRangeError = dateRangeError,
                Header = header,
                MeterOptions = meterOptions,
                ShowMeterColumn = showMeterColumn,
                ChartCard = BuildMeterDataChartCard(selectedRange, null),
                ResetUrl = resetUrl,
                Navigation = navigation,
            });
        }

        var chartTask = apiClient.GetConsumptionAnalyticsAsync(
            scope: "user",
            scopeId: currentUser.UserId,
            meterId: selectedMeterId,
            timeRange: selectedRange,
            from: from,
            to: to,
            cancellationToken: cancellationToken);

        var readingsTask = apiClient.GetMeterReadingsPagedAsync(
            new MeterReadingPagedApiQuery
            {
                UserId = currentUser.UserId,
                MeterId = selectedMeterId,
                From = from,
                To = to,
                Page = currentPage,
                PageSize = DefaultListPageSize,
                SortBy = "readingTime",
                SortDir = "desc",
            },
            cancellationToken);

        await Task.WhenAll(chartTask, readingsTask);
        var chartResult = await chartTask;
        var readingsResult = await readingsTask;

        var culture = CultureInfo.CurrentCulture;
        var readings = (readingsResult.Value?.Items ?? [])
            .Select(r => new EndUserMeterReadingRowViewModel(
                ReadingId: r.ReadingId,
                MeterNumber: r.MeterNumber,
                ReadingTimeLabel: FormatIstDateTime(r.ReadingTime),
                ReadingValueLabel: $"{r.ReadingValue.ToString("N2", culture)} kWh",
                DifferenceLabel: r.Consumption is decimal diff
                    ? $"{diff.ToString("N2", culture)} kWh"
                    : "—",
                NotesLabel: !string.IsNullOrWhiteSpace(r.Notes)
                    ? r.Notes
                    : (!string.IsNullOrWhiteSpace(r.Source) ? r.Source : "—")))
            .ToArray();

        var pagination = readingsResult.Value is not null
            ? BuildMeterDataPagination(selectedMeterId, selectedRange, from, to, readingsResult.Value)
            : null;

        return View(new EndUserMeterDataViewModel
        {
            UserId = currentUser.UserId,
            CustomerName = currentUser.FullName,
            SelectedMeterId = selectedMeterId,
            SelectedTimeRange = selectedRange,
            FromDate = from,
            ToDate = to,
            Header = header,
            MeterOptions = meterOptions,
            ShowMeterColumn = showMeterColumn,
            ChartCard = BuildMeterDataChartCard(selectedRange, chartResult.Value),
            ConsumptionChart = MapChartSeries(chartResult.Value),
            Readings = readings,
            TotalReadings = readingsResult.Value?.TotalCount ?? 0,
            Pagination = pagination,
            ResetUrl = resetUrl,
            ChartErrorMessage = chartResult.IsSuccess ? null : chartResult.ErrorMessage,
            ReadingsErrorMessage = readingsResult.IsSuccess ? null : readingsResult.ErrorMessage,
            Navigation = navigation,
        });
    }

    [HttpGet("/user/meter-data/live")]
    public async Task<IActionResult> MeterDataLive(
        int? meterId = null,
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is not int userId)
        {
            return Unauthorized();
        }

        if (from.HasValue != to.HasValue || (from.HasValue && to.HasValue && from.Value > to.Value))
        {
            return BadRequest(new { message = L["EndUser_InvalidDateRange"].Value });
        }

        var selectedRange = NormalizeMeterDataTimeRange(timeRange);
        var currentPage = Math.Max(1, page);
        var selectedMeterId = meterId is > 0 ? meterId : null;

        var metersResult = await apiClient.GetMetersPagedAsync(
            new MeterPagedApiQuery { UserId = userId, Page = 1, PageSize = 100 },
            cancellationToken);
        var ownedMeters = metersResult.Value?.Items ?? [];
        if (selectedMeterId.HasValue && ownedMeters.All(m => m.MeterId != selectedMeterId.Value))
        {
            return NotFound();
        }

        var chartTask = apiClient.GetConsumptionAnalyticsAsync(
            scope: "user",
            scopeId: userId,
            meterId: selectedMeterId,
            timeRange: selectedRange,
            from: from,
            to: to,
            cancellationToken: cancellationToken);
        var readingsTask = apiClient.GetMeterReadingsPagedAsync(
            new MeterReadingPagedApiQuery
            {
                UserId = userId,
                MeterId = selectedMeterId,
                From = from,
                To = to,
                Page = currentPage,
                PageSize = DefaultListPageSize,
                SortBy = "readingTime",
                SortDir = "desc",
            },
            cancellationToken);
        var unreadTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);

        await Task.WhenAll(chartTask, readingsTask, unreadTask);

        var culture = CultureInfo.CurrentCulture;
        var readings = (readingsTask.Result.Value?.Items ?? [])
            .Select(r => new
            {
                readingTimeLabel = FormatIstDateTime(r.ReadingTime),
                meterNumber = r.MeterNumber,
                readingValueLabel = $"{r.ReadingValue.ToString("N2", culture)} kWh",
                differenceLabel = r.Consumption is decimal diff
                    ? $"{diff.ToString("N2", culture)} kWh"
                    : "—",
                notesLabel = !string.IsNullOrWhiteSpace(r.Notes)
                    ? r.Notes
                    : (!string.IsNullOrWhiteSpace(r.Source) ? r.Source : "—"),
            })
            .ToArray();

        var totalReadings = readingsTask.Result.Value?.TotalCount ?? 0;
        var cadenceLabel = selectedRange == "Day" ? L["Common_Hourly"].Value : L["Common_Daily"].Value;
        var countLabel = totalReadings == 1
            ? L["Common_RecordCountOne", totalReadings].Value
            : L["Common_RecordCountOther", totalReadings].Value;

        return Json(new
        {
            totalReadings,
            totalReadingsBadge = $"{cadenceLabel} · {countLabel}",
            showMeterColumn = !selectedMeterId.HasValue && ownedMeters.Count > 1,
            unreadCount = unreadTask.Result.IsSuccess && unreadTask.Result.Value is not null
                ? unreadTask.Result.Value.UnreadCount
                : (int?)null,
            chart = MapChartSeries(chartTask.Result.Value),
            readings,
        });
    }

    [HttpGet("/user/alerts")]
    public async Task<IActionResult> Alerts(
        string? filter = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = L["EndUser_AlertsTitle"].Value;

        var selectedFilter = NormalizeAlertsFilter(filter);
        var currentPage = Math.Max(1, page);

        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Challenge();
        }

        var navigation = RoleNavigationCatalog.Create(authUser, "alerts");
        ViewData["RoleNavigation"] = navigation;

        var header = new PageHeaderViewModel(
            Title: L["EndUser_AlertsTitle"].Value,
            Subtitle: L["EndUser_AlertsSubtitleForCustomer", currentUser.FullName].Value,
            Eyebrow: L["Role_EndUser"].Value,
            ActionLabel: L["Common_BackToDashboard"].Value,
            ActionUrl: Url.Action("Dashboard", "EndUser"));

        if (!string.Equals(currentUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(new EndUserAlertsViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                SelectedFilter = selectedFilter,
                Header = header,
                ErrorMessage = L["EndUser_AlertsConsumerOnly"].Value,
                Navigation = navigation,
            });
        }

        var (listResult, unreadCount, items) = await LoadNotificationsWithDeliveriesAsync(
            currentUser.UserId,
            selectedFilter,
            currentPage,
            cancellationToken);

        if (!listResult.IsSuccess || listResult.Value is null)
        {
            return View(new EndUserAlertsViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                SelectedFilter = selectedFilter,
                AllFilterUrl = BuildAlertsUrl("All", 1),
                UnreadFilterUrl = BuildAlertsUrl("Unread", 1),
                Header = header,
                ErrorMessage = listResult.ErrorMessage ?? L["EndUser_NotificationsLoadError"].Value,
                Navigation = navigation,
            });
        }

        var paged = listResult.Value;
        navigation = RoleNavigationCatalog.WithUnreadCount(navigation, unreadCount);
        ViewData["RoleNavigation"] = navigation;

        return View(new EndUserAlertsViewModel
        {
            UserId = currentUser.UserId,
            CustomerName = currentUser.FullName,
            SelectedFilter = selectedFilter,
            UnreadCount = unreadCount,
            TotalCount = paged.TotalCount,
            AllFilterUrl = BuildAlertsUrl("All", 1),
            UnreadFilterUrl = BuildAlertsUrl("Unread", 1),
            Header = header,
            Items = items,
            Pagination = BuildAlertsPagination(selectedFilter, paged),
            Navigation = navigation,
        });
    }

    [HttpGet("/user/alerts/live")]
    public async Task<IActionResult> AlertsLive(
        string? filter = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is not int userId)
        {
            return Unauthorized();
        }

        var selectedFilter = NormalizeAlertsFilter(filter);
        var currentPage = Math.Max(1, page);

        var (listResult, unreadCount, items) = await LoadNotificationsWithDeliveriesAsync(
            userId,
            selectedFilter,
            currentPage,
            cancellationToken);

        if (!listResult.IsSuccess || listResult.Value is null)
        {
            return StatusCode(
                listResult.StatusCode ?? StatusCodes.Status502BadGateway,
                new { message = listResult.ErrorMessage ?? L["EndUser_NotificationsLoadError"].Value });
        }

        var paged = listResult.Value;
        return Json(new
        {
            filter = selectedFilter,
            unreadCount,
            totalCount = paged.TotalCount,
            totalCountLabel = paged.TotalCount == 1
                ? L["EndUser_NotificationCountOne", paged.TotalCount].Value
                : L["EndUser_NotificationCountOther", paged.TotalCount].Value,
            items = items.Select(i => new
            {
                notificationId = i.NotificationId,
                title = i.Title,
                message = i.Message,
                typeLabel = i.TypeLabel,
                iconKey = i.IconKey,
                isRead = i.IsRead,
                createdAtLabel = i.CreatedAtLabel,
                createdAtIso = i.CreatedAtIso,
                deliveries = (i.Deliveries ?? []).Select(d => new
                {
                    channelLabel = d.ChannelLabel,
                    statusLabel = d.StatusLabel,
                    tone = d.Tone,
                    tooltip = d.Tooltip,
                }),
            }),
        });
    }

    [HttpPost("/user/alerts/{notificationId:int}/read")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkNotificationRead(
        int notificationId,
        string? filter = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Challenge();
        }

        var selectedFilter = NormalizeAlertsFilter(filter);
        var currentPage = Math.Max(1, page);

        var result = await apiClient.MarkNotificationReadAsync(notificationId, cancellationToken);
        if (IsJsonNotificationRequest())
        {
            if (!result.IsSuccess || result.Value is null)
            {
                return StatusCode(
                    result.StatusCode ?? StatusCodes.Status400BadRequest,
                    new { error = result.ErrorMessage ?? L["EndUser_MarkReadError"].Value });
            }

            return Json(new
            {
                unreadCount = result.Value.UnreadCount,
                notificationId = result.Value.Notification.NotificationId,
            });
        }

        if (!result.IsSuccess)
        {
            if (result.StatusCode == StatusCodes.Status401Unauthorized)
            {
                return Challenge();
            }

            TempData["AlertErrorMessage"] = result.ErrorMessage ?? L["EndUser_MarkReadError"].Value;
        }
        else
        {
            TempData["AlertStatusMessage"] = L["EndUser_MarkedReadSingle"].Value;
        }

        return RedirectToAction(nameof(Alerts), new
        {
            filter = selectedFilter == "All" ? null : selectedFilter,
            page = currentPage > 1 ? currentPage : (int?)null,
        });
    }

    [HttpPost("/user/alerts/read-all")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllNotificationsRead(
        string? filter = null,
        CancellationToken cancellationToken = default)
    {
        if (currentUserAccessor.UserId is null)
        {
            return Challenge();
        }

        var selectedFilter = NormalizeAlertsFilter(filter);
        var result = await apiClient.MarkAllNotificationsReadAsync(cancellationToken);
        if (IsJsonNotificationRequest())
        {
            if (!result.IsSuccess || result.Value is null)
            {
                return StatusCode(
                    result.StatusCode ?? StatusCodes.Status400BadRequest,
                    new { error = result.ErrorMessage ?? L["EndUser_MarkAllReadError"].Value });
            }

            var message = result.Value.MarkedCount switch
            {
                0 => L["EndUser_AllAlreadyRead"].Value,
                1 => L["EndUser_MarkedCountOne", result.Value.MarkedCount].Value,
                _ => L["EndUser_MarkedCountOther", result.Value.MarkedCount].Value,
            };

            return Json(new
            {
                unreadCount = result.Value.UnreadCount,
                markedCount = result.Value.MarkedCount,
                message,
            });
        }

        if (!result.IsSuccess || result.Value is null)
        {
            if (result.StatusCode == StatusCodes.Status401Unauthorized)
            {
                return Challenge();
            }

            TempData["AlertErrorMessage"] = result.ErrorMessage ?? L["EndUser_MarkAllReadError"].Value;
        }
        else
        {
            var marked = result.Value.MarkedCount;
            TempData["AlertStatusMessage"] = marked switch
            {
                0 => L["EndUser_AllAlreadyRead"].Value,
                1 => L["EndUser_MarkedCountOne", marked].Value,
                _ => L["EndUser_MarkedCountOther", marked].Value,
            };
        }

        return RedirectToAction(nameof(Alerts), new
        {
            filter = selectedFilter == "All" ? null : selectedFilter,
        });
    }

    private IReadOnlyList<EndUserBillRowViewModel> MapBillRows(
        IReadOnlyList<BillListItemApiResponse> items,
        CultureInfo culture)
    {
        return items
            .Select(bill =>
            {
                var currency = string.IsNullOrWhiteSpace(bill.Currency) ? "INR" : bill.Currency!;
                var lateFeeLabel = bill.LateFee is > 0m
                    ? L["EndUser_LateFeeIncluded", FormatCurrency(bill.LateFee.Value, currency)].Value
                    : null;

                return new EndUserBillRowViewModel(
                    BillId: bill.BillId,
                    BillingMonthLabel: bill.BillingMonth.ToString("MMMM yyyy", culture),
                    UnitsLabel: $"{bill.TotalConsumptionKwh.ToString("N2", culture)} kWh",
                    AmountLabel: FormatCurrency(bill.TotalAmount, currency),
                    DueDateLabel: bill.DueDate.ToString("dd MMM yyyy", culture),
                    PaidOnLabel: bill.PaidOn is DateOnly paidOn ? paidOn.ToString("dd MMM yyyy", culture) : null,
                    Status: new StatusBadgeViewModel(bill.Status),
                    IsPayable: !string.Equals(bill.Status, "Paid", StringComparison.OrdinalIgnoreCase),
                    ViewUrl: Url.Action("BillDetails", "EndUser", new { billId = bill.BillId }) ?? $"/user/bills/{bill.BillId}",
                    MeterNumberLabel: string.IsNullOrWhiteSpace(bill.MeterNumber) ? "—" : bill.MeterNumber!,
                    LateFeeLabel: lateFeeLabel,
                    TotalAmountValue: bill.TotalAmount,
                    LateFeeValue: bill.LateFee,
                    Currency: currency);
            })
            .ToArray();
    }

    private IReadOnlyList<EndUserPaymentHistoryRowViewModel> MapPaymentHistoryRows(
        IReadOnlyList<PaymentTransactionApiResponse> items,
        CultureInfo culture)
    {
        return items
            .Select(tx =>
            {
                var currency = string.IsNullOrWhiteSpace(tx.Currency) ? "INR" : tx.Currency;
                var completedOrCreated = tx.CompletedAtUtc ?? tx.CreatedAtUtc;
                var billingMonthLabel = DateOnly.TryParse(tx.BillingMonth, CultureInfo.InvariantCulture, out var parsedMonth)
                    ? parsedMonth.ToString("MMMM yyyy", culture)
                    : tx.BillingMonth;
                var reference = tx.ReceiptNumber ?? tx.GatewayPaymentId ?? tx.GatewayOrderId ?? "—";

                return new EndUserPaymentHistoryRowViewModel(
                    PaymentTransactionId: tx.PaymentTransactionId,
                    BillId: tx.BillId,
                    TimestampLabel: FormatIstDateTime(completedOrCreated),
                    BillingMonthLabel: billingMonthLabel,
                    MeterNumberLabel: string.IsNullOrWhiteSpace(tx.MeterNumber) ? "—" : tx.MeterNumber,
                    Provider: tx.Provider,
                    PaymentMethodLabel: string.IsNullOrWhiteSpace(tx.PaymentMethod) ? "—" : tx.PaymentMethod!,
                    AmountLabel: FormatCurrency(tx.Amount, currency),
                    Status: new StatusBadgeViewModel(tx.Status),
                    IsSucceeded: string.Equals(tx.Status, "Succeeded", StringComparison.OrdinalIgnoreCase),
                    ReferenceLabel: reference,
                    FailureReason: tx.FailureReason,
                    ViewBillUrl: Url.Action("BillDetails", "EndUser", new { billId = tx.BillId }) ?? $"/user/bills/{tx.BillId}",
                    ReceiptDownloadUrl: Url.Action("DownloadPaymentReceiptPdf", "EndUser", new { paymentTransactionId = tx.PaymentTransactionId }) ?? $"/user/payments/{tx.PaymentTransactionId}/receipt");
            })
            .ToArray();
    }

    private IActionResult ApiErrorJsonResult<T>(ApiReadResult<T> result, string fallbackMessage)
    {
        var statusCode = result.StatusCode ?? StatusCodes.Status502BadGateway;
        return StatusCode(statusCode, new
        {
            message = result.ErrorMessage ?? fallbackMessage,
            errorCode = result.ErrorCode,
            validationErrors = result.ValidationErrors,
        });
    }

    private string ResolvePaymentStatusLabel(string status) =>
        status.Trim().ToLowerInvariant() switch
        {
            "succeeded" => L["Status_Succeeded"].Value,
            "created" => L["Status_Created"].Value,
            "pendingverification" => L["Status_PendingVerification"].Value,
            "capturedunapplied" => L["Status_CapturedUnapplied"].Value,
            "failed" => L["Status_Failed"].Value,
            "cancelled" => L["Status_Cancelled"].Value,
            "expired" => L["Status_Expired"].Value,
            _ => status,
        };

    private async Task<(ApiReadResult<PagedApiResponse<NotificationListItemApiResponse>> ListResult, int UnreadCount, IReadOnlyList<EndUserNotificationItemViewModel> Items)> LoadNotificationsWithDeliveriesAsync(
        int userId,
        string selectedFilter,
        int currentPage,
        CancellationToken cancellationToken)
    {
        var listTask = apiClient.GetNotificationsPagedAsync(
            new NotificationPagedApiQuery
            {
                UserId = userId,
                IsRead = selectedFilter == "Unread" ? false : null,
                Page = currentPage,
                PageSize = DefaultListPageSize,
                SortBy = "createdAt",
                SortDir = "desc",
            },
            cancellationToken);

        var unreadCountTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);
        var deliveriesTask = apiClient.GetNotificationDeliveriesPagedAsync(
            new NotificationDeliveryPagedApiQuery
            {
                UserId = userId,
                Page = 1,
                PageSize = 50,
                SortBy = "createdAtUtc",
                SortDir = "desc",
            },
            cancellationToken);

        await Task.WhenAll(listTask, unreadCountTask, deliveriesTask);
        var listResult = await listTask;
        var unreadResult = await unreadCountTask;
        var deliveriesResult = await deliveriesTask;

        if (!listResult.IsSuccess || listResult.Value is null)
        {
            return (listResult, 0, []);
        }

        var paged = listResult.Value;
        var unreadCount = unreadResult.IsSuccess && unreadResult.Value is not null
            ? unreadResult.Value.UnreadCount
            : paged.Items.Count(n => !n.IsRead);

        var deliveriesByNotification = (deliveriesResult.IsSuccess && deliveriesResult.Value is not null
                ? deliveriesResult.Value.Items
                : [])
            .Where(d => d.NotificationId.HasValue && !string.Equals(d.Channel, "InApp", StringComparison.OrdinalIgnoreCase))
            .GroupBy(d => d.NotificationId!.Value)
            .ToDictionary(g => g.Key, g => g.ToArray());

        var items = paged.Items
            .Select(n =>
            {
                IReadOnlyList<EndUserNotificationDeliveryBadgeViewModel>? deliveryBadges = null;
                if (deliveriesByNotification.TryGetValue(n.NotificationId, out var matched))
                {
                    deliveryBadges = matched.Select(d => MapDeliveryBadge(d)).ToArray();
                }

                return new EndUserNotificationItemViewModel(
                    NotificationId: n.NotificationId,
                    Title: n.Title,
                    Message: string.IsNullOrWhiteSpace(n.Message) ? L["EndUser_NoAdditionalDetails"].Value : n.Message,
                    TypeLabel: FormatNotificationTypeLabel(n.Type),
                    IconKey: ResolveNotificationIconKey(n.Type),
                    IsRead: n.IsRead,
                    CreatedAtLabel: FormatIstDateTime(n.CreatedAt),
                    CreatedAtIso: n.CreatedAt?.ToString("O", CultureInfo.InvariantCulture),
                    Deliveries: deliveryBadges);
            })
            .ToArray();

        return (listResult, unreadCount, items);
    }

    private EndUserNotificationDeliveryBadgeViewModel MapDeliveryBadge(NotificationDeliveryApiResponse delivery)
    {
        var channelLabel = delivery.Channel?.Trim().ToLowerInvariant() switch
        {
            "email" => L["EndUser_ChannelEmail"].Value,
            "sms" => L["EndUser_ChannelSms"].Value,
            _ => L["EndUser_ChannelInApp"].Value,
        };

        var (statusLabel, tone) = delivery.Status switch
        {
            "ConfirmedDelivered" => (L["EndUser_DeliveryConfirmed"].Value, "success"),
            "ProviderAccepted" => (L["EndUser_DeliveryAccepted"].Value, "info"),
            "Simulated" => (L["EndUser_DeliverySimulated"].Value, "neutral"),
            "SuppressedByPreference" => (L["EndUser_DeliverySuppressed"].Value, "neutral"),
            "RetryableFailed" or "TerminalFailed" => (L["EndUser_DeliveryFailed"].Value, "danger"),
            _ => (L["EndUser_DeliveryPending"].Value, "neutral"),
        };

        return new EndUserNotificationDeliveryBadgeViewModel(channelLabel, statusLabel, tone, delivery.ErrorMessage);
    }

    private bool IsJsonNotificationRequest()
        => string.Equals(Request.Headers["X-MDMS-Notification-Partial"], "1", StringComparison.Ordinal)
           || Request.Headers.Accept.Any(a => a?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true);

    private EndUserDashboardViewModel MapDashboardViewModel(
        EndUserDashboardApiResponse dashboard,
        ChartSeriesApiResponse? chart,
        string? chartError,
        string selectedTimeRange,
        RoleNavigationViewModel? navigation)
    {
        var culture = CultureInfo.CurrentCulture;
        var subtitleParts = new List<string> { L["EndUser_Welcome", dashboard.CustomerName].Value };
        if (!string.IsNullOrWhiteSpace(dashboard.ZoneName))
        {
            subtitleParts.Add(L["EndUser_ZoneNamed", dashboard.ZoneName].Value);
        }

        var header = new PageHeaderViewModel(
            Title: L["Nav_Dashboard"].Value,
            Subtitle: string.Join(" · ", subtitleParts),
            Eyebrow: L["Role_EndUser"].Value);

        var billsUrl = Url.Action("Bills", "EndUser") ?? "/user/bills";
        var meterDataUrl = Url.Action("MeterData", "EndUser") ?? "/user/meter-data";
        var alertsUrl = Url.Action("Alerts", "EndUser") ?? "/user/alerts";

        var summaryCards = new List<StatCardViewModel>
        {
            new(
                Label: L["EndUser_CurrentConsumption"].Value,
                Value: $"{dashboard.CurrentConsumptionKwh.ToString("N2", culture)} {dashboard.Unit}",
                Hint: dashboard.LatestReadingDate is DateOnly readingDate
                    ? L["EndUser_LatestDayCaptionWithDate", dashboard.LatestDayConsumptionKwh.ToString("N2", culture), dashboard.Unit, readingDate.ToString("dd MMM yyyy", culture)].Value
                    : L["EndUser_NoRecentReadings"].Value,
                Url: meterDataUrl,
                Icon: "zap"),
            new(
                Label: L["EndUser_CurrentMonthlyBill"].Value,
                Value: dashboard.CurrentBillAmount is decimal billAmount
                    ? FormatCurrency(billAmount, dashboard.Currency)
                    : "—",
                Hint: dashboard.CurrentBillDueDate is DateOnly dueDate
                    ? L["EndUser_BillDueCaption", dueDate.ToString("dd MMM yyyy", culture), L[$"Status_{dashboard.CurrentBillStatus ?? "Pending"}"].Value].Value
                    : L["EndUser_NoBillAvailable"].Value,
                Url: billsUrl,
                Icon: "file"),
            new(
                Label: L["EndUser_OutstandingBalance"].Value,
                Value: FormatCurrency(dashboard.OutstandingBalance, dashboard.Currency),
                Hint: dashboard.UnpaidBillCount switch
                {
                    0 => L["EndUser_AllBillsPaid"].Value,
                    1 => L["EndUser_UnpaidBillsCountOne", dashboard.UnpaidBillCount].Value,
                    _ => L["EndUser_UnpaidBillsCountOther", dashboard.UnpaidBillCount].Value,
                },
                Url: billsUrl,
                Icon: "credit-card",
                Tone: dashboard.UnpaidBillCount > 0 ? "alert" : null),
            new(
                Label: L["EndUser_LastPayment"].Value,
                Value: dashboard.LastPaymentAmount is decimal paidAmount
                    ? FormatCurrency(paidAmount, dashboard.Currency)
                    : "—",
                Hint: dashboard.LastPaidOn is DateOnly paidOn
                    ? L["EndUser_PaidOn", paidOn.ToString("dd MMM yyyy", culture)].Value
                    : L["EndUser_NoPaymentRecorded"].Value,
                Url: Url.Action("Bills", "EndUser", new { tab = "history" }) ?? "/user/bills?tab=history",
                Icon: "activity"),
        };

        var quickActions = new List<EndUserQuickActionViewModel>
        {
            new("pay-bill", L["EndUser_PayBill"].Value, L["EndUser_PayBillDesc"].Value, billsUrl),
            new("bill-history", L["EndUser_ViewBillHistory"].Value, L["EndUser_ViewBillHistoryDesc"].Value, billsUrl),
            new("meter-data", L["EndUser_ViewDetailedUsage"].Value, L["EndUser_ViewDetailedUsageDesc"].Value, meterDataUrl),
            new("alerts", L["EndUser_ManageNotifications"].Value, L["EndUser_ManageNotificationsDesc"].Value, alertsUrl),
        };

        var meters = dashboard.Meters
            .Select(m => new EndUserDashboardMeterViewModel(
                m.MeterId,
                m.MeterNumber,
                m.Status,
                m.TariffCategory,
                m.LastReading,
                m.LastSyncedAt,
                m.LastReadingSource))
            .ToArray();

        return new EndUserDashboardViewModel
        {
            UserId = dashboard.UserId,
            CustomerName = dashboard.CustomerName,
            ZoneId = dashboard.ZoneId,
            ZoneName = dashboard.ZoneName,
            MeterCount = dashboard.MeterCount,
            ActiveMeterCount = dashboard.ActiveMeterCount,
            SourceMeterId = dashboard.SourceMeterId,
            SourceMeterNumber = dashboard.SourceMeterNumber,
            LastSyncedAt = dashboard.LastSyncedAt,
            LastReadingSource = dashboard.LastReadingSource,
            LatestReadingDate = dashboard.LatestReadingDate,
            TodayDateLabel = FormatIstTodayLabel(),
            LastSyncedLabel = FormatIstDateTime(dashboard.LastSyncedAt),
            CurrentConsumptionKwh = dashboard.CurrentConsumptionKwh,
            LatestDayConsumptionKwh = dashboard.LatestDayConsumptionKwh,
            HasConsumptionData = dashboard.HasConsumptionData,
            CurrentBillId = dashboard.CurrentBillId,
            CurrentBillingMonth = dashboard.CurrentBillingMonth,
            CurrentBillAmount = dashboard.CurrentBillAmount,
            CurrentBillDueDate = dashboard.CurrentBillDueDate,
            CurrentBillStatus = dashboard.CurrentBillStatus,
            OutstandingBalance = dashboard.OutstandingBalance,
            UnpaidBillCount = dashboard.UnpaidBillCount,
            LastPaymentAmount = dashboard.LastPaymentAmount,
            LastPaidOn = dashboard.LastPaidOn,
            Unit = dashboard.Unit,
            Currency = dashboard.Currency,
            Meters = meters,
            Header = header,
            SummaryCards = summaryCards,
            QuickActions = quickActions,
            SelectedTimeRange = selectedTimeRange,
            ChartCard = BuildDashboardChartCard(selectedTimeRange, chart),
            ConsumptionChart = MapChartSeries(chart),
            ChartErrorMessage = chartError,
            Navigation = navigation,
        };
    }

    private ChartCardViewModel BuildDashboardChartCard(string selectedTimeRange, ChartSeriesApiResponse? chart)
    {
        string subtitle;
        if (chart is not null)
        {
            var granularityLabel = ChartContextHelper.FormatGranularityLabel(chart.Granularity);
            subtitle = $"{granularityLabel} ({chart.Unit})";
        }
        else
        {
            subtitle = L["EndUser_ComparisonDefaultSubtitle"].Value;
        }

        return new ChartCardViewModel(
            CanvasId: "end-user-consumption-chart",
            Title: L["EndUser_ConsumptionOverview"].Value,
            Subtitle: subtitle,
            AccessibleDescription: L["EndUser_ConsumptionChartAria", selectedTimeRange].Value,
            TimeRange: new TimeRangeToggleViewModel("end-user-consumption", selectedTimeRange));
    }

    private ChartCardViewModel BuildMeterDataChartCard(string selectedRange, ChartSeriesApiResponse? chart)
    {
        string subtitle;
        if (chart is not null)
        {
            var granularityLabel = ChartContextHelper.FormatGranularityLabel(chart.Granularity);
            subtitle = $"{granularityLabel} ({chart.Unit})";
        }
        else
        {
            subtitle = L["EndUser_ComparisonDefaultSubtitle"].Value;
        }

        return new ChartCardViewModel(
            CanvasId: "meter-data-comparison-chart",
            Title: L["EndUser_ComparisonTitle"].Value,
            Subtitle: subtitle,
            AccessibleDescription: L["EndUser_ComparisonChartAria", selectedRange].Value,
            TimeRange: new TimeRangeToggleViewModel("end-user-meter-data", selectedRange, ["Day", "Week", "Month"]));
    }

    private static EndUserConsumptionChartViewModel? MapChartSeries(ChartSeriesApiResponse? chart)
    {
        if (chart is null)
        {
            return null;
        }

        var points = chart.Points
            .Select(p => new EndUserChartPointViewModel(
                p.Label,
                p.PeriodStart,
                p.PeriodEnd,
                p.CurrentKwh,
                p.PreviousKwh,
                p.HasData))
            .ToArray();

        return new EndUserConsumptionChartViewModel(
            chart.TimeRange,
            chart.Granularity,
            chart.From,
            chart.To,
            chart.PreviousFrom,
            chart.PreviousTo,
            chart.Unit,
            chart.TotalCurrentKwh,
            chart.TotalPreviousKwh,
            chart.AveragePerBucketKwh,
            chart.ChangePercent,
            chart.PeakLabel,
            chart.PeakKwh,
            chart.HasData,
            points);
    }

    private IReadOnlyList<EndUserBillColumnViewModel> BuildBillColumns(
        string status,
        string activeSortBy,
        string activeSortDir)
    {
        EndUserBillColumnViewModel MakeCol(string key, string label, string align = "left")
        {
            var isCurrent = string.Equals(activeSortBy, key, StringComparison.OrdinalIgnoreCase);
            var nextDir = isCurrent && string.Equals(activeSortDir, "desc", StringComparison.OrdinalIgnoreCase)
                ? "asc"
                : "desc";
            var url = BuildBillsUrl(status, page: 1, sortBy: key, sortDir: nextDir);
            return new EndUserBillColumnViewModel(
                key,
                label,
                url,
                isCurrent ? activeSortDir : null,
                align);
        }

        return
        [
            MakeCol("billingMonth", L["EndUser_BillingMonth"].Value),
            new("meterNumber", L["EndUser_MeterLabel"].Value, string.Empty, null, "left"),
            new("units", L["EndUser_Units"].Value, string.Empty, null, "right"),
            MakeCol("totalAmount", L["EndUser_Amount"].Value, "right"),
            MakeCol("dueDate", L["EndUser_DueDate"].Value),
            MakeCol("status", L["Common_Status"].Value, "center"),
        ];
    }

    private PaginationViewModel? BuildBillsPagination(
        string status,
        string sortBy,
        string sortDir,
        PagedApiResponse<BillListItemApiResponse> paged)
    {
        if (paged.TotalPages <= 0)
        {
            return null;
        }

        var links = Enumerable.Range(1, paged.TotalPages)
            .Select(p => new PaginationLinkViewModel(
                Page: p,
                Url: BuildBillsUrl(status, p, sortBy, sortDir),
                IsCurrent: p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            CurrentPage: paged.Page,
            PageSize: paged.PageSize,
            TotalRecords: paged.TotalCount,
            Links: links,
            PreviousUrl: paged.HasPrevious ? BuildBillsUrl(status, paged.Page - 1, sortBy, sortDir) : null,
            NextUrl: paged.HasNext ? BuildBillsUrl(status, paged.Page + 1, sortBy, sortDir) : null);
    }

    private PaginationViewModel? BuildMeterDataPagination(
        int? meterId,
        string timeRange,
        DateOnly? from,
        DateOnly? to,
        PagedApiResponse<MeterReadingListItemApiResponse> paged)
    {
        if (paged.TotalPages <= 0)
        {
            return null;
        }

        const int maxVisibleLinks = 5;
        var startPage = Math.Max(1, paged.Page - 2);
        var endPage = Math.Min(paged.TotalPages, startPage + maxVisibleLinks - 1);
        startPage = Math.Max(1, endPage - maxVisibleLinks + 1);

        var links = Enumerable.Range(startPage, endPage - startPage + 1)
            .Select(p => new PaginationLinkViewModel(
                Page: p,
                Url: BuildMeterDataUrl(meterId, timeRange, from, to, p),
                IsCurrent: p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            CurrentPage: paged.Page,
            PageSize: paged.PageSize,
            TotalRecords: paged.TotalCount,
            Links: links,
            PreviousUrl: paged.HasPrevious ? BuildMeterDataUrl(meterId, timeRange, from, to, paged.Page - 1) : null,
            NextUrl: paged.HasNext ? BuildMeterDataUrl(meterId, timeRange, from, to, paged.Page + 1) : null);
    }

    private PaginationViewModel? BuildAlertsPagination(
        string filter,
        PagedApiResponse<NotificationListItemApiResponse> paged)
    {
        if (paged.TotalPages <= 1)
        {
            return null;
        }

        var links = Enumerable.Range(1, paged.TotalPages)
            .Select(p => new PaginationLinkViewModel(
                Page: p,
                Url: BuildAlertsUrl(filter, p),
                IsCurrent: p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            CurrentPage: paged.Page,
            PageSize: paged.PageSize,
            TotalRecords: paged.TotalCount,
            Links: links,
            PreviousUrl: paged.HasPrevious ? BuildAlertsUrl(filter, paged.Page - 1) : null,
            NextUrl: paged.HasNext ? BuildAlertsUrl(filter, paged.Page + 1) : null);
    }

    private string BuildBillsUrl(string status, int page, string sortBy, string sortDir)
        => Url.Action("Bills", "EndUser", new
        {
            status = status == "All" ? null : status,
            page,
            sortBy,
            sortDir,
        }) ?? $"/user/bills?page={page}";

    private string BuildMeterDataUrl(
        int? meterId,
        string timeRange,
        DateOnly? from,
        DateOnly? to,
        int page)
        => Url.Action("MeterData", "EndUser", new
        {
            meterId,
            timeRange,
            from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            page,
        }) ?? $"/user/meter-data?timeRange={timeRange}&page={page}";

    private string BuildAlertsUrl(string filter, int page)
        => Url.Action("Alerts", "EndUser", new
        {
            filter = filter == "All" ? null : filter,
            page,
        }) ?? $"/user/alerts?page={page}";

    private async Task<RoleNavigationViewModel?> BuildNavigationAsync(
        AuthUserApiResponse authUser,
        string activeKey,
        CancellationToken cancellationToken)
    {
        var navigation = RoleNavigationCatalog.Create(authUser, activeKey);
        var unreadResult = await apiClient.GetUnreadNotificationCountAsync(cancellationToken);
        if (unreadResult.IsSuccess && unreadResult.Value is not null)
        {
            navigation = RoleNavigationCatalog.WithUnreadCount(navigation, unreadResult.Value.UnreadCount);
        }

        return navigation;
    }

    private IReadOnlyList<SelectOptionViewModel> BuildBillStatusOptions(string selectedStatus) =>
    [
        new("All", L["EndUser_AllBills"].Value, selectedStatus == "All"),
        new("Pending", L["Status_Pending"].Value, selectedStatus == "Pending"),
        new("Paid", L["Status_Paid"].Value, selectedStatus == "Paid"),
        new("Overdue", L["Status_Overdue"].Value, selectedStatus == "Overdue"),
    ];

    private IReadOnlyList<SelectOptionViewModel> BuildMeterOptions(
        IReadOnlyList<MeterListItemApiResponse> meters,
        int? selectedMeterId)
    {
        var options = new List<SelectOptionViewModel>
        {
            new("", meters.Count > 1 ? L["EndUser_AllMetersCount", meters.Count].Value : L["EndUser_AllMeters"].Value, !selectedMeterId.HasValue),
        };

        foreach (var meter in meters.OrderBy(m => m.MeterId))
        {
            var label = string.IsNullOrWhiteSpace(meter.TariffCategory)
                ? meter.MeterNumber
                : $"{meter.MeterNumber} · {meter.TariffCategory}";
            options.Add(new(meter.MeterId.ToString(), label, selectedMeterId == meter.MeterId));
        }

        return options;
    }

    private EndUserDashboardViewModel BuildDashboardErrorModel(string selectedTimeRange, string errorMessage) =>
        new()
        {
            SelectedTimeRange = selectedTimeRange,
            ChartCard = BuildDashboardChartCard(selectedTimeRange, null),
            ErrorMessage = errorMessage,
        };

    private EndUserBillsViewModel BuildBillsErrorModel(
        string status,
        string sortBy,
        string sortDir,
        int page,
        string errorMessage,
        int? userId = null,
        RoleNavigationViewModel? navigation = null) =>
        new()
        {
            UserId = userId,
            SelectedStatus = status,
            SortBy = sortBy,
            SortDir = sortDir,
            Page = page,
            PageSize = BillsPageSize,
            StatusOptions = BuildBillStatusOptions(status),
            ErrorMessage = errorMessage,
            Navigation = navigation,
        };

    private EndUserMeterDataViewModel BuildMeterDataErrorModel(
        string selectedRange,
        DateOnly? from,
        DateOnly? to,
        string errorMessage,
        int? userId = null,
        RoleNavigationViewModel? navigation = null,
        PageHeaderViewModel? header = null) =>
        new()
        {
            UserId = userId,
            SelectedTimeRange = selectedRange,
            FromDate = from,
            ToDate = to,
            Header = header ?? new PageHeaderViewModel(L["Nav_MeterData"].Value, L["EndUser_MeterDataDefaultSubtitle"].Value, L["Role_EndUser"].Value),
            ChartCard = BuildMeterDataChartCard(selectedRange, null),
            ErrorMessage = errorMessage,
            Navigation = navigation,
        };

    private static EndUserAlertsViewModel BuildAlertsErrorModel(string selectedFilter, string errorMessage) =>
        new()
        {
            SelectedFilter = selectedFilter,
            ErrorMessage = errorMessage,
        };

    private static string NormalizeDashboardTimeRange(string? timeRange) =>
        timeRange?.Trim().ToLowerInvariant() switch
        {
            "day" => "Day",
            "week" => "Week",
            "month" => "Month",
            "year" => "Year",
            _ => DefaultDashboardTimeRange,
        };

    private static string NormalizeMeterDataTimeRange(string? timeRange) =>
        timeRange?.Trim().ToLowerInvariant() switch
        {
            "day" => "Day",
            "month" => "Month",
            _ => "Week",
        };

    private static string NormalizeBillStatus(string? status) =>
        status?.Trim().ToLowerInvariant() switch
        {
            "pending" => "Pending",
            "paid" => "Paid",
            "overdue" => "Overdue",
            _ => "All",
        };

    private static string NormalizeBillSortBy(string? sortBy) =>
        sortBy?.Trim().ToLowerInvariant() switch
        {
            "totalamount" => "totalAmount",
            "duedate" => "dueDate",
            "status" => "status",
            _ => "billingMonth",
        };

    private static string NormalizeBillsTab(string? tab) =>
        string.Equals(tab?.Trim(), "history", StringComparison.OrdinalIgnoreCase) ? "history" : "bills";

    private static string NormalizeHistoryStatus(string? status) =>
        status?.Trim().ToLowerInvariant() switch
        {
            "succeeded" => "Succeeded",
            "created" => "Created",
            "pendingverification" => "PendingVerification",
            "capturedunapplied" => "CapturedUnapplied",
            "failed" => "Failed",
            "cancelled" => "Cancelled",
            "expired" => "Expired",
            _ => "All",
        };

    private static string NormalizeHistoryProvider(string? provider) =>
        provider?.Trim().ToLowerInvariant() switch
        {
            "razorpay" => "Razorpay",
            "mock" => "Mock",
            _ => "All",
        };

    private static string NormalizeHistorySortBy(string? sortBy) =>
        sortBy?.Trim().ToLowerInvariant() switch
        {
            "completedatutc" => "completedAtUtc",
            "amount" => "amount",
            "status" => "status",
            "provider" => "provider",
            "billingmonth" => "billingMonth",
            _ => "createdAtUtc",
        };

    private IReadOnlyList<SelectOptionViewModel> BuildHistoryStatusOptions(string selected) =>
    [
        new("All", L["EndUser_AllPaymentStatuses"].Value, selected == "All"),
        new("Succeeded", L["Status_Succeeded"].Value, selected == "Succeeded"),
        new("Created", L["Status_Created"].Value, selected == "Created"),
        new("PendingVerification", L["Status_PendingVerification"].Value, selected == "PendingVerification"),
        new("CapturedUnapplied", L["Status_CapturedUnapplied"].Value, selected == "CapturedUnapplied"),
        new("Failed", L["Status_Failed"].Value, selected == "Failed"),
        new("Cancelled", L["Status_Cancelled"].Value, selected == "Cancelled"),
        new("Expired", L["Status_Expired"].Value, selected == "Expired"),
    ];

    private IReadOnlyList<SelectOptionViewModel> BuildHistoryProviderOptions(string selected) =>
    [
        new("All", L["EndUser_AllProviders"].Value, selected == "All"),
        new("Razorpay", "Razorpay", selected == "Razorpay"),
        new("Mock", "Mock", selected == "Mock"),
    ];

    private string BuildHistoryUrl(
        string status,
        string provider,
        string? search,
        int page,
        string sortBy,
        string sortDir)
        => Url.Action("Bills", "EndUser", new
        {
            tab = "history",
            historyStatus = status == "All" ? null : status,
            historyProvider = provider == "All" ? null : provider,
            search = string.IsNullOrWhiteSpace(search) ? null : search,
            historyPage = page,
            historySortBy = sortBy,
            historySortDir = sortDir,
        }) ?? $"/user/bills?tab=history&historyPage={page}";

    private IReadOnlyList<EndUserBillColumnViewModel> BuildHistoryColumns(
        string status,
        string provider,
        string? search,
        string activeSortBy,
        string activeSortDir)
    {
        EndUserBillColumnViewModel MakeCol(string key, string label, string align = "left")
        {
            var isCurrent = string.Equals(activeSortBy, key, StringComparison.OrdinalIgnoreCase);
            var nextDir = isCurrent && string.Equals(activeSortDir, "desc", StringComparison.OrdinalIgnoreCase)
                ? "asc"
                : "desc";
            var url = BuildHistoryUrl(status, provider, search, page: 1, sortBy: key, sortDir: nextDir);
            return new EndUserBillColumnViewModel(
                key,
                label,
                url,
                isCurrent ? activeSortDir : null,
                align);
        }

        return
        [
            MakeCol("createdAtUtc", L["EndUser_ColTimestamp"].Value),
            MakeCol("billingMonth", L["EndUser_ColBill"].Value),
            MakeCol("provider", L["EndUser_ColMethod"].Value),
            MakeCol("amount", L["EndUser_Amount"].Value, "right"),
            MakeCol("status", L["Common_Status"].Value, "center"),
            new("reference", L["EndUser_ColReference"].Value, string.Empty, null, "left"),
        ];
    }

    private PaginationViewModel? BuildHistoryPagination(
        string status,
        string provider,
        string? search,
        string sortBy,
        string sortDir,
        PagedApiResponse<PaymentTransactionApiResponse> paged)
    {
        if (paged.TotalPages <= 0)
        {
            return null;
        }

        const int maxVisibleLinks = 5;
        var startPage = Math.Max(1, paged.Page - 2);
        var endPage = Math.Min(paged.TotalPages, startPage + maxVisibleLinks - 1);
        startPage = Math.Max(1, endPage - maxVisibleLinks + 1);

        var links = Enumerable.Range(startPage, endPage - startPage + 1)
            .Select(p => new PaginationLinkViewModel(
                Page: p,
                Url: BuildHistoryUrl(status, provider, search, p, sortBy, sortDir),
                IsCurrent: p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            CurrentPage: paged.Page,
            PageSize: paged.PageSize,
            TotalRecords: paged.TotalCount,
            Links: links,
            PreviousUrl: paged.HasPrevious ? BuildHistoryUrl(status, provider, search, paged.Page - 1, sortBy, sortDir) : null,
            NextUrl: paged.HasNext ? BuildHistoryUrl(status, provider, search, paged.Page + 1, sortBy, sortDir) : null);
    }

    private static string NormalizeSortDir(string? sortDir) =>
        string.Equals(sortDir?.Trim(), "asc", StringComparison.OrdinalIgnoreCase)
            ? "asc"
            : "desc";

    private static string NormalizeAlertsFilter(string? filter) =>
        string.Equals(filter?.Trim(), "unread", StringComparison.OrdinalIgnoreCase)
            ? "Unread"
            : "All";

    private static string ResolveNotificationIconKey(string? type)
    {
        var value = type?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Contains("bill")) return "credit-card";
        if (value.Contains("payment")) return "check-circle";
        if (value.Contains("maintenance")) return "wrench";
        if (value.Contains("consumption") || value.Contains("usage")) return "zap";
        return "gauge";
    }

    private string FormatNotificationTypeLabel(string? type) =>
        type?.Trim() switch
        {
            "HighConsumption" => L["EndUser_HighConsumptionType"].Value,
            null or "" => L["EndUser_UpdateType"].Value,
            var t => t,
        };

    private string FormatCurrency(decimal amount, string currency) => enterpriseFormatting.FormatCurrency(amount, currency);

    private string FormatIstTodayLabel()
    {
        return enterpriseFormatting.FormatFullDate(enterpriseFormatting.Today);
    }


    private string FormatIstDateTime(DateTime? utcTime)
    {
        if (utcTime is null)
        {
            return "—";
        }

        var normalizedUtc = utcTime.Value.Kind == DateTimeKind.Utc ? utcTime.Value : DateTime.SpecifyKind(utcTime.Value, DateTimeKind.Utc);
        return enterpriseFormatting.FormatDateTime(normalizedUtc);
    }
}
