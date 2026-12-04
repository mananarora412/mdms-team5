using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EndUserDashboardController(IMdmsApiClient apiClient) : Controller
{
    private const string DefaultTimeRange = "Week";
    private static readonly CultureInfo IndianCulture = CultureInfo.GetCultureInfo("en-IN");
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet("/user/dashboard")]
    public async Task<IActionResult> Dashboard(
        int? userId,
        string? timeRange = null,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Dashboard";
        var selectedTimeRange = NormalizeTimeRange(timeRange);

        if (userId is <= 0)
        {
            return View(BuildErrorModel(
                selectedTimeRange,
                "Choose a valid consumer identity to preview the End-user dashboard."));
        }

        UserApiResponse? demoUser;
        Task<ApiReadResult<EndUserDashboardApiResponse>> dashboardTask;
        Task<ApiReadResult<ChartSeriesApiResponse>> chartTask;

        if (userId is > 0)
        {
            var userTask = apiClient.GetUserAsync(userId.Value, cancellationToken);
            dashboardTask = apiClient.GetEndUserDashboardAsync(userId.Value, cancellationToken);
            chartTask = apiClient.GetConsumptionAnalyticsAsync("user", userId.Value, timeRange: selectedTimeRange, cancellationToken: cancellationToken);
            await Task.WhenAll(userTask, dashboardTask, chartTask);

            var userResult = await userTask;
            demoUser = userResult.Value;

            if (!userResult.IsSuccess && demoUser is null)
            {
                var dashboardCheck = await dashboardTask;
                return View(BuildErrorModel(
                    selectedTimeRange,
                    dashboardCheck.ErrorMessage ?? userResult.ErrorMessage ?? "The requested consumer identity was not found."));
            }
        }
        else
        {
            var usersResult = await apiClient.GetUsersAsync(cancellationToken);
            if (!usersResult.IsSuccess)
            {
                return View(BuildErrorModel(
                    selectedTimeRange,
                    usersResult.ErrorMessage ?? "Demo consumer identities could not be loaded."));
            }

            demoUser = (usersResult.Value ?? [])
                .Where(u => string.Equals(u.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(u => string.Equals(u.Status, "Active", StringComparison.OrdinalIgnoreCase))
                .ThenBy(u => u.UserId)
                .FirstOrDefault();

            if (demoUser is null)
            {
                return View(BuildErrorModel(
                    selectedTimeRange,
                    "No consumer identities are available to preview."));
            }

            dashboardTask = apiClient.GetEndUserDashboardAsync(demoUser.UserId, cancellationToken);
            chartTask = apiClient.GetConsumptionAnalyticsAsync("user", demoUser.UserId, timeRange: selectedTimeRange, cancellationToken: cancellationToken);
            await Task.WhenAll(dashboardTask, chartTask);
        }

        if (demoUser is null)
        {
            return View(BuildErrorModel(
                selectedTimeRange,
                "The requested consumer identity was not found."));
        }

        var navigation = RoleNavigationCatalog.Create(demoUser, "dashboard");
        ViewData["DemoUserId"] = demoUser.UserId;
        ViewData["RoleNavigation"] = navigation;

        var dashboardResult = await dashboardTask;
        var chartResult = await chartTask;

        if (!dashboardResult.IsSuccess || dashboardResult.Value is null)
        {
            return View(new EndUserDashboardViewModel
            {
                UserId = demoUser.UserId,
                CustomerName = demoUser.FullName,
                ZoneId = demoUser.ZoneId,
                SelectedTimeRange = selectedTimeRange,
                ChartCard = BuildChartCard(selectedTimeRange, chartResult.Value),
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
        int userId,
        string? timeRange = null,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
        {
            return BadRequest(new { message = "A valid consumer userId is required." });
        }

        var normalizedRange = NormalizeTimeRange(timeRange);
        var result = await apiClient.GetConsumptionAnalyticsAsync("user", userId, timeRange: normalizedRange, cancellationToken: cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return StatusCode(
                StatusCodes.Status502BadGateway,
                new { message = result.ErrorMessage ?? "Consumption chart data could not be loaded." });
        }

        return Json(MapChartSeries(result.Value));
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

        var summaryCards = new List<StatCardViewModel>
        {
            new(
                Label: "Current Consumption",
                Value: $"{dashboard.CurrentConsumptionKwh.ToString("N2", IndianCulture)} {dashboard.Unit}",
                Hint: dashboard.LatestReadingDate is DateOnly readingDate
                    ? $"Latest day: {dashboard.LatestDayConsumptionKwh.ToString("N2", IndianCulture)} {dashboard.Unit} ({readingDate.ToString("dd MMM yyyy", IndianCulture)})"
                    : "No recent readings available",
                Url: Url.Action("MeterData", "EndUserMeterData", new { userId = dashboard.UserId })),
            new(
                Label: "Current Monthly Bill",
                Value: dashboard.CurrentBillAmount is decimal billAmount
                    ? FormatCurrency(billAmount, dashboard.Currency)
                    : "—",
                Hint: dashboard.CurrentBillDueDate is DateOnly dueDate
                    ? $"Due {dueDate.ToString("dd MMM yyyy", IndianCulture)} · {dashboard.CurrentBillStatus ?? "Pending"}"
                    : "No bill generated yet",
                Url: Url.Action("Bills", "EndUserBills", new { userId = dashboard.UserId })),
            new(
                Label: "Outstanding Balance",
                Value: FormatCurrency(dashboard.OutstandingBalance, dashboard.Currency),
                Hint: dashboard.UnpaidBillCount switch
                {
                    0 => "All bills paid",
                    1 => "1 unpaid bill",
                    _ => $"{dashboard.UnpaidBillCount} unpaid bills",
                },
                Url: Url.Action("Bills", "EndUserBills", new { userId = dashboard.UserId })),
            new(
                Label: "Last Payment",
                Value: dashboard.LastPaymentAmount is decimal paidAmount
                    ? FormatCurrency(paidAmount, dashboard.Currency)
                    : "—",
                Hint: dashboard.LastPaidOn is DateOnly paidOn
                    ? $"Paid on {paidOn.ToString("dd MMM yyyy", IndianCulture)}"
                    : "No payments recorded",
                Url: Url.Action("Bills", "EndUserBills", new { userId = dashboard.UserId })),
        };

        var quickActions = new List<EndUserQuickActionViewModel>
        {
            new(
                "pay-bill",
                "Pay Bill",
                "Review current due amount and billing status",
                Url.Action("Bills", "EndUserBills", new { userId = dashboard.UserId }) ?? "/user/bills"),
            new(
                "bill-history",
                "View Bill History",
                "Browse all monthly statements since joining",
                Url.Action("Bills", "EndUserBills", new { userId = dashboard.UserId }) ?? "/user/bills"),
            new(
                "meter-data",
                "View Detailed Usage",
                "Inspect interval readings across your meters",
                Url.Action("MeterData", "EndUserMeterData", new { userId = dashboard.UserId }) ?? "/user/meter-data"),
            new(
                "alerts",
                "Manage Notifications",
                "View billing, usage, and maintenance alerts",
                Url.Action("Alerts", "EndUserAlerts", new { userId = dashboard.UserId }) ?? "/user/alerts"),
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
            LastSyncedLabel = FormatIstDateTimeLabel(dashboard.LastSyncedAt),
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
            ChartCard = BuildChartCard(selectedTimeRange, chart),
            ConsumptionChart = MapChartSeries(chart),
            ChartErrorMessage = chartError,
            Navigation = navigation,
        };
    }

    private static ChartCardViewModel BuildChartCard(string selectedTimeRange, ChartSeriesApiResponse? chart)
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

    private static EndUserDashboardViewModel BuildErrorModel(string selectedTimeRange, string errorMessage) =>
        new()
        {
            SelectedTimeRange = selectedTimeRange,
            ChartCard = BuildChartCard(selectedTimeRange, null),
            ErrorMessage = errorMessage,
        };

    private static string NormalizeTimeRange(string? timeRange) =>
        timeRange?.Trim().ToLowerInvariant() switch
        {
            "day" => "Day",
            "week" => "Week",
            "month" => "Month",
            "year" => "Year",
            _ => DefaultTimeRange,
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

    private static string FormatIstDateTimeLabel(DateTime? utcTime)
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
