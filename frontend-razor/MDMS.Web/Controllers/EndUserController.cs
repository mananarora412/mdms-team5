using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Policy = MdmsPolicies.ConsumerOnly)]
public sealed class EndUserController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor) : Controller
{
    private const string DefaultDashboardTimeRange = "Week";
    private const int BillsPageSize = 6;
    private const int DefaultListPageSize = 10;
    private static readonly CultureInfo IndianCulture = CultureInfo.GetCultureInfo("en-IN");
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet("/user/dashboard")]
    public async Task<IActionResult> Dashboard(
        string? timeRange = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Dashboard";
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
                ErrorMessage = dashboardResult.ErrorMessage ?? "End-user dashboard data could not be loaded.",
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
                new { message = result.ErrorMessage ?? "Consumption chart data could not be loaded." });
        }

        return Json(MapChartSeries(result.Value));
    }

    [HttpGet("/user/bills")]
    public async Task<IActionResult> Bills(
        string? status = null,
        int page = 1,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Bills & Payments";

        var normalizedStatus = NormalizeBillStatus(status);
        var normalizedSortBy = NormalizeBillSortBy(sortBy);
        var normalizedSortDir = NormalizeSortDir(sortDir);
        var currentPage = Math.Max(1, page);

        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Challenge();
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

        var navigation = await BuildNavigationAsync(authUser, "bills", cancellationToken);
        ViewData["RoleNavigation"] = navigation;

        var header = new PageHeaderViewModel(
            Title: "Bills & Payments",
            Subtitle: $"Monthly electricity statements and payment history for {currentUser.FullName}.",
            Eyebrow: navigation?.RoleLabel ?? "End-user",
            ActionLabel: "Back to dashboard",
            ActionUrl: Url.Action("Dashboard", "EndUser"));

        if (billsError is not null || pagedBills is null)
        {
            return View(new EndUserBillsViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                SelectedStatus = normalizedStatus,
                SortBy = normalizedSortBy,
                SortDir = normalizedSortDir,
                Page = currentPage,
                PageSize = BillsPageSize,
                Header = header,
                StatusOptions = BuildBillStatusOptions(normalizedStatus),
                ErrorMessage = billsError ?? "Bills could not be loaded.",
                Navigation = navigation,
            });
        }

        var columns = BuildBillColumns(normalizedStatus, normalizedSortBy, normalizedSortDir);
        var rows = pagedBills.Items
            .Select(bill => new EndUserBillRowViewModel(
                BillId: bill.BillId,
                BillingMonthLabel: bill.BillingMonth.ToString("MMMM yyyy", IndianCulture),
                UnitsLabel: $"{bill.TotalConsumptionKwh.ToString("N2", IndianCulture)} kWh",
                AmountLabel: $"₹{bill.TotalAmount.ToString("N2", IndianCulture)}",
                DueDateLabel: bill.DueDate.ToString("dd MMM yyyy", IndianCulture),
                PaidOnLabel: bill.PaidOn is DateOnly paidOn ? paidOn.ToString("dd MMM yyyy", IndianCulture) : null,
                Status: new StatusBadgeViewModel(bill.Status),
                IsPayable: !string.Equals(bill.Status, "Paid", StringComparison.OrdinalIgnoreCase),
                ViewUrl: Url.Action("BillDetails", "EndUser", new { billId = bill.BillId }) ?? $"/user/bills/{bill.BillId}"))
            .ToArray();

        var pagination = BuildBillsPagination(
            normalizedStatus,
            normalizedSortBy,
            normalizedSortDir,
            pagedBills);

        return View(new EndUserBillsViewModel
        {
            UserId = currentUser.UserId,
            CustomerName = currentUser.FullName,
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

    [HttpGet("/user/bills/{billId:int}")]
    public async Task<IActionResult> BillDetails(
        int billId,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Bill Details";

        var authUser = currentUserAccessor.GetCurrentUser();
        var currentUser = currentUserAccessor.ToUserApiResponse();
        if (authUser is null || currentUser is null)
        {
            return Challenge();
        }

        var billResult = billId > 0
            ? await apiClient.GetBillDetailsAsync(billId, currentUser.UserId, cancellationToken: cancellationToken)
            : ApiReadResult<BillDetailApiResponse>.Failure("The requested bill was not found.", StatusCodes.Status404NotFound);

        var navigation = await BuildNavigationAsync(authUser, "bills", cancellationToken);
        ViewData["RoleNavigation"] = navigation;

        var backUrl = Url.Action("Bills", "EndUser") ?? "/user/bills";

        if (!string.Equals(currentUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(new EndUserBillDetailsViewModel
            {
                UserId = currentUser.UserId,
                BillId = billId,
                BackToBillsUrl = backUrl,
                ErrorMessage = "Bill details are available only for Consumer accounts.",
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
                ErrorMessage = notFound ? null : (billResult.ErrorMessage ?? "Bill details could not be loaded."),
                Navigation = navigation,
            });
        }

        var detail = billResult.Value;
        var dailyCostSubtotal = detail.BillDays.Sum(d => d.Cost);
        var billDays = detail.BillDays
            .Select(day => new EndUserBillDayRowViewModel(
                BillDayId: day.BillDayId,
                ReadingDateLabel: day.ReadingDate.ToString("dd MMM yyyy", IndianCulture),
                MeterReadingLabel: $"{day.MeterReading.ToString("N2", IndianCulture)} kWh",
                ConsumptionLabel: $"{day.Consumption.ToString("N2", IndianCulture)} kWh",
                CostLabel: FormatCurrency(day.Cost, detail.Currency)))
            .ToArray();

        return View(new EndUserBillDetailsViewModel
        {
            UserId = currentUser.UserId,
            BillId = detail.BillId,
            CustomerName = detail.CustomerName,
            CustomerEmail = detail.CustomerEmail,
            CustomerPhone = detail.CustomerPhone,
            ZoneName = detail.ZoneName,
            BillingMonthLabel = detail.BillingMonth.ToString("MMMM yyyy", IndianCulture),
            TotalAmountLabel = FormatCurrency(detail.TotalAmount, detail.Currency),
            DailyCostSubtotalLabel = FormatCurrency(dailyCostSubtotal, detail.Currency),
            TotalConsumptionLabel = $"{detail.TotalConsumptionKwh.ToString("N2", IndianCulture)} kWh",
            DueDateLabel = detail.DueDate.ToString("dd MMM yyyy", IndianCulture),
            PaidOnLabel = detail.PaidOn is DateOnly paidOn ? paidOn.ToString("dd MMM yyyy", IndianCulture) : null,
            Status = new StatusBadgeViewModel(detail.Status),
            MeterNumbers = detail.MeterNumbers,
            BillDays = billDays,
            BackToBillsUrl = backUrl,
            Navigation = navigation,
        });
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
        ViewData["Title"] = "Meter Data";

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
            Title: "Meter Data",
            Subtitle: $"Detailed electricity usage and readings for {currentUser.FullName}.",
            Eyebrow: navigation?.RoleLabel ?? "End-user",
            ActionLabel: "Back to dashboard",
            ActionUrl: Url.Action("Dashboard", "EndUser"));

        if (!string.Equals(currentUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(BuildMeterDataErrorModel(
                selectedRange,
                from,
                to,
                "Meter Data is available only for Consumer accounts.",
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
                ErrorMessage = "The selected meter was not found for this consumer account.",
                Navigation = navigation,
            });
        }

        string? dateRangeError = null;
        if (from.HasValue != to.HasValue)
        {
            dateRangeError = "Please provide both From and To dates together, or clear both.";
        }
        else if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            dateRangeError = "From date cannot be later than To date.";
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

        var readings = (readingsResult.Value?.Items ?? [])
            .Select(r => new EndUserMeterReadingRowViewModel(
                ReadingId: r.ReadingId,
                MeterNumber: r.MeterNumber,
                ReadingTimeLabel: FormatIstDateTime(r.ReadingTime),
                ReadingValueLabel: $"{r.ReadingValue.ToString("N2", IndianCulture)} kWh",
                DifferenceLabel: r.Consumption is decimal diff
                    ? $"{diff.ToString("N2", IndianCulture)} kWh"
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

    [HttpGet("/user/alerts")]
    public async Task<IActionResult> Alerts(
        string? filter = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Alerts & Notifications";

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
            Title: "Alerts & notifications",
            Subtitle: $"Billing reminders, meter activity, and service updates for {currentUser.FullName}.",
            Eyebrow: navigation?.RoleLabel ?? "End-user",
            ActionLabel: "Back to dashboard",
            ActionUrl: Url.Action("Dashboard", "EndUser"));

        if (!string.Equals(currentUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(new EndUserAlertsViewModel
            {
                UserId = currentUser.UserId,
                CustomerName = currentUser.FullName,
                SelectedFilter = selectedFilter,
                Header = header,
                ErrorMessage = "Alerts & Notifications is available only for Consumer accounts.",
                Navigation = navigation,
            });
        }

        var listTask = apiClient.GetNotificationsPagedAsync(
            new NotificationPagedApiQuery
            {
                UserId = currentUser.UserId,
                IsRead = selectedFilter == "Unread" ? false : null,
                Page = currentPage,
                PageSize = DefaultListPageSize,
                SortBy = "createdAt",
                SortDir = "desc",
            },
            cancellationToken);

        var unreadCountTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);

        await Task.WhenAll(listTask, unreadCountTask);
        var listResult = await listTask;
        var unreadResult = await unreadCountTask;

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
                ErrorMessage = listResult.ErrorMessage ?? "Notifications could not be loaded.",
                Navigation = navigation,
            });
        }

        var paged = listResult.Value;
        var unreadCount = unreadResult.IsSuccess && unreadResult.Value is not null
            ? unreadResult.Value.UnreadCount
            : paged.Items.Count(n => !n.IsRead);

        navigation = RoleNavigationCatalog.WithUnreadCount(navigation, unreadCount);
        ViewData["RoleNavigation"] = navigation;

        var items = paged.Items
            .Select(n => new EndUserNotificationItemViewModel(
                NotificationId: n.NotificationId,
                Title: n.Title,
                Message: string.IsNullOrWhiteSpace(n.Message) ? "No additional details." : n.Message,
                TypeLabel: FormatNotificationTypeLabel(n.Type),
                IconKey: ResolveNotificationIconKey(n.Type),
                IsRead: n.IsRead,
                CreatedAtLabel: FormatIstDateTime(n.CreatedAt),
                CreatedAtIso: n.CreatedAt?.ToString("O", CultureInfo.InvariantCulture)))
            .ToArray();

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
        if (!result.IsSuccess)
        {
            if (result.StatusCode == StatusCodes.Status401Unauthorized)
            {
                return Challenge();
            }

            TempData["AlertErrorMessage"] = result.ErrorMessage ?? "Could not mark notification as read.";
        }
        else
        {
            TempData["AlertStatusMessage"] = "Notification marked as read.";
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
        if (!result.IsSuccess || result.Value is null)
        {
            if (result.StatusCode == StatusCodes.Status401Unauthorized)
            {
                return Challenge();
            }

            TempData["AlertErrorMessage"] = result.ErrorMessage ?? "Could not mark all notifications as read.";
        }
        else
        {
            var marked = result.Value.MarkedCount;
            TempData["AlertStatusMessage"] = marked > 0
                ? $"Marked {marked} notification{(marked == 1 ? string.Empty : "s")} as read."
                : "All notifications are already read.";
        }

        return RedirectToAction(nameof(Alerts), new
        {
            filter = selectedFilter == "All" ? null : selectedFilter,
        });
    }

    private EndUserDashboardViewModel MapDashboardViewModel(
        EndUserDashboardApiResponse dashboard,
        ChartSeriesApiResponse? chart,
        string? chartError,
        string selectedTimeRange,
        RoleNavigationViewModel? navigation)
    {
        var subtitleParts = new List<string> { $"Welcome back, {dashboard.CustomerName}" };
        if (!string.IsNullOrWhiteSpace(dashboard.ZoneName))
        {
            subtitleParts.Add($"{dashboard.ZoneName} Zone");
        }

        var header = new PageHeaderViewModel(
            Title: "Dashboard",
            Subtitle: string.Join(" · ", subtitleParts),
            Eyebrow: navigation?.RoleLabel ?? "End-user");

        var billsUrl = Url.Action("Bills", "EndUser") ?? "/user/bills";
        var meterDataUrl = Url.Action("MeterData", "EndUser") ?? "/user/meter-data";
        var alertsUrl = Url.Action("Alerts", "EndUser") ?? "/user/alerts";

        var summaryCards = new List<StatCardViewModel>
        {
            new(
                Label: "Current Consumption",
                Value: $"{dashboard.CurrentConsumptionKwh.ToString("N2", IndianCulture)} {dashboard.Unit}",
                Hint: dashboard.LatestReadingDate is DateOnly readingDate
                    ? $"Latest day: {dashboard.LatestDayConsumptionKwh.ToString("N2", IndianCulture)} {dashboard.Unit} ({readingDate.ToString("dd MMM yyyy", IndianCulture)})"
                    : "No recent readings available",
                Url: meterDataUrl,
                Icon: "zap"),
            new(
                Label: "Current Monthly Bill",
                Value: dashboard.CurrentBillAmount is decimal billAmount
                    ? FormatCurrency(billAmount, dashboard.Currency)
                    : "—",
                Hint: dashboard.CurrentBillDueDate is DateOnly dueDate
                    ? $"Due {dueDate.ToString("dd MMM yyyy", IndianCulture)} · {dashboard.CurrentBillStatus ?? "Pending"}"
                    : "No bill generated yet",
                Url: billsUrl,
                Icon: "file"),
            new(
                Label: "Outstanding Balance",
                Value: FormatCurrency(dashboard.OutstandingBalance, dashboard.Currency),
                Hint: dashboard.UnpaidBillCount switch
                {
                    0 => "All bills paid",
                    1 => "1 unpaid bill",
                    _ => $"{dashboard.UnpaidBillCount} unpaid bills",
                },
                Url: billsUrl,
                Icon: "credit-card",
                Tone: dashboard.UnpaidBillCount > 0 ? "alert" : null),
            new(
                Label: "Last Payment",
                Value: dashboard.LastPaymentAmount is decimal paidAmount
                    ? FormatCurrency(paidAmount, dashboard.Currency)
                    : "—",
                Hint: dashboard.LastPaidOn is DateOnly paidOn
                    ? $"Paid on {paidOn.ToString("dd MMM yyyy", IndianCulture)}"
                    : "No payments recorded",
                Url: billsUrl,
                Icon: "activity"),
        };

        var quickActions = new List<EndUserQuickActionViewModel>
        {
            new("pay-bill", "Pay Bill", "Review current due amount and billing status", billsUrl),
            new("bill-history", "View Bill History", "Browse all monthly statements since joining", billsUrl),
            new("meter-data", "View Detailed Usage", "Inspect interval readings across your meters", meterDataUrl),
            new("alerts", "Manage Notifications", "View billing, usage, and maintenance alerts", alertsUrl),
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

    private static ChartCardViewModel BuildDashboardChartCard(string selectedTimeRange, ChartSeriesApiResponse? chart)
    {
        var subtitle = chart is not null
            ? $"{chart.From.ToString("dd MMM yyyy", IndianCulture)} – {chart.To.ToString("dd MMM yyyy", IndianCulture)} ({chart.Granularity})"
            : $"{selectedTimeRange} energy consumption trend";

        return new ChartCardViewModel(
            CanvasId: "end-user-consumption-chart",
            Title: "Consumption overview",
            Subtitle: subtitle,
            AccessibleDescription: $"End-user electricity consumption chart for {selectedTimeRange} range",
            TimeRange: new TimeRangeToggleViewModel("end-user-consumption", selectedTimeRange));
    }

    private static ChartCardViewModel BuildMeterDataChartCard(string selectedRange, ChartSeriesApiResponse? chart)
    {
        var subtitle = chart is not null
            ? $"{chart.From.ToString("dd MMM yyyy", IndianCulture)} – {chart.To.ToString("dd MMM yyyy", IndianCulture)} compared with previous period"
            : "Current usage compared with the previous period.";

        return new ChartCardViewModel(
            CanvasId: "meter-data-comparison-chart",
            Title: "Consumption comparison",
            Subtitle: subtitle,
            AccessibleDescription: $"{selectedRange} comparison of electricity consumption",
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
            MakeCol("billingMonth", "Billing month"),
            new("units", "Units", string.Empty, null, "right"),
            MakeCol("totalAmount", "Amount", "right"),
            MakeCol("dueDate", "Due date"),
            MakeCol("status", "Status", "center"),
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

    private static IReadOnlyList<SelectOptionViewModel> BuildBillStatusOptions(string selectedStatus) =>
    [
        new("All", "All bills", selectedStatus == "All"),
        new("Pending", "Pending", selectedStatus == "Pending"),
        new("Paid", "Paid", selectedStatus == "Paid"),
        new("Overdue", "Overdue", selectedStatus == "Overdue"),
    ];

    private static IReadOnlyList<SelectOptionViewModel> BuildMeterOptions(
        IReadOnlyList<MeterListItemApiResponse> meters,
        int? selectedMeterId)
    {
        var options = new List<SelectOptionViewModel>
        {
            new("", meters.Count > 1 ? $"All meters ({meters.Count})" : "All meters", !selectedMeterId.HasValue),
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

    private static EndUserDashboardViewModel BuildDashboardErrorModel(string selectedTimeRange, string errorMessage) =>
        new()
        {
            SelectedTimeRange = selectedTimeRange,
            ChartCard = BuildDashboardChartCard(selectedTimeRange, null),
            ErrorMessage = errorMessage,
        };

    private static EndUserBillsViewModel BuildBillsErrorModel(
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

    private static EndUserMeterDataViewModel BuildMeterDataErrorModel(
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
            Header = header ?? new PageHeaderViewModel("Meter Data", "Explore detailed electricity usage and meter readings.", "End-user"),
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

    private static string FormatNotificationTypeLabel(string? type) =>
        type?.Trim() switch
        {
            "HighConsumption" => "High consumption",
            null or "" => "Update",
            var t => t,
        };

    private static string FormatCurrency(decimal amount, string currency) =>
        string.Equals(currency, "INR", StringComparison.OrdinalIgnoreCase)
            ? $"₹{amount.ToString("N2", IndianCulture)}"
            : $"{currency} {amount.ToString("N2", IndianCulture)}";

    private static string FormatIstTodayLabel()
    {
        var istNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, IstTimeZone);
        return istNow.ToString("dddd, dd MMMM yyyy", IndianCulture);
    }

    private static string FormatIstDateTime(DateTime? utcTime)
    {
        if (utcTime is null)
        {
            return "—";
        }

        var normalizedUtc = utcTime.Value.Kind == DateTimeKind.Utc
            ? utcTime.Value
            : DateTime.SpecifyKind(utcTime.Value, DateTimeKind.Utc);
        var istTime = TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, IstTimeZone);
        return istTime.ToString("dd MMM yyyy, hh:mm tt", IndianCulture);
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("IST", TimeSpan.FromHours(5.5), "India Standard Time", "India Standard Time");
    }
}
