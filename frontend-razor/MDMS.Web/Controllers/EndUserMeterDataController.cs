using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EndUserMeterDataController(IMdmsApiClient apiClient) : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly CultureInfo IndianCulture = CultureInfo.GetCultureInfo("en-IN");
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet("/user/meter-data")]
    public async Task<IActionResult> MeterData(
        int? userId,
        int? meterId = null,
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Meter Data";

        var selectedRange = NormalizeTimeRange(timeRange);
        var currentPage = Math.Max(1, page);

        if (userId is <= 0)
        {
            return View(BuildErrorModel(
                selectedRange,
                from,
                to,
                "Choose a valid consumer identity to view meter data."));
        }

        UserApiResponse? demoUser;
        IReadOnlyList<MeterListItemApiResponse> ownedMeters;

        if (userId is > 0)
        {
            var userTask = apiClient.GetUserAsync(userId.Value, cancellationToken);
            var metersTask = apiClient.GetMetersPagedAsync(
                new MeterPagedApiQuery
                {
                    UserId = userId.Value,
                    Page = 1,
                    PageSize = 100,
                },
                cancellationToken);

            await Task.WhenAll(userTask, metersTask);
            var userResult = await userTask;
            var metersResult = await metersTask;

            demoUser = userResult.Value;
            ownedMeters = metersResult.Value?.Items ?? [];

            if (!userResult.IsSuccess && demoUser is null)
            {
                return View(BuildErrorModel(
                    selectedRange,
                    from,
                    to,
                    userResult.ErrorMessage ?? "The requested consumer identity was not found."));
            }
        }
        else
        {
            var usersResult = await apiClient.GetUsersAsync(cancellationToken);
            if (!usersResult.IsSuccess)
            {
                return View(BuildErrorModel(
                    selectedRange,
                    from,
                    to,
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
                    selectedRange,
                    from,
                    to,
                    "No consumer identities are available to preview."));
            }

            var metersResult = await apiClient.GetMetersPagedAsync(
                new MeterPagedApiQuery
                {
                    UserId = demoUser.UserId,
                    Page = 1,
                    PageSize = 100,
                },
                cancellationToken);
            ownedMeters = metersResult.Value?.Items ?? [];
        }

        if (demoUser is null)
        {
            return View(BuildErrorModel(
                selectedRange,
                from,
                to,
                "The requested consumer identity was not found."));
        }

        var navigation = RoleNavigationCatalog.Create(demoUser, "meter-data");
        ViewData["DemoUserId"] = demoUser.UserId;
        ViewData["RoleNavigation"] = navigation;

        var header = new PageHeaderViewModel(
            Title: "Meter Data",
            Subtitle: $"Detailed electricity usage and readings for {demoUser.FullName}.",
            Eyebrow: navigation?.RoleLabel ?? "End-user",
            ActionLabel: "Back to dashboard",
            ActionUrl: Url.Action("Dashboard", "EndUserDashboard", new { userId = demoUser.UserId }));

        if (!string.Equals(demoUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(BuildErrorModel(
                selectedRange,
                from,
                to,
                "Meter Data is available only for Consumer demo identities.",
                demoUser.UserId,
                navigation,
                header));
        }

        var selectedMeterId = meterId is > 0 ? meterId : null;
        if (selectedMeterId.HasValue && ownedMeters.All(m => m.MeterId != selectedMeterId.Value))
        {
            return View(new EndUserMeterDataViewModel
            {
                UserId = demoUser.UserId,
                CustomerName = demoUser.FullName,
                SelectedMeterId = selectedMeterId,
                SelectedTimeRange = selectedRange,
                FromDate = from,
                ToDate = to,
                Header = header,
                MeterOptions = BuildMeterOptions(ownedMeters, null),
                ShowMeterColumn = ownedMeters.Count > 1,
                ChartCard = BuildChartCard(selectedRange, null),
                ResetUrl = BuildMeterDataUrl(demoUser.UserId, null, selectedRange, null, null, 1),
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
        var resetUrl = BuildMeterDataUrl(demoUser.UserId, null, selectedRange, null, null, 1);

        if (dateRangeError is not null)
        {
            return View(new EndUserMeterDataViewModel
            {
                UserId = demoUser.UserId,
                CustomerName = demoUser.FullName,
                SelectedMeterId = selectedMeterId,
                SelectedTimeRange = selectedRange,
                FromDate = from,
                ToDate = to,
                DateRangeError = dateRangeError,
                Header = header,
                MeterOptions = meterOptions,
                ShowMeterColumn = showMeterColumn,
                ChartCard = BuildChartCard(selectedRange, null),
                ResetUrl = resetUrl,
                Navigation = navigation,
            });
        }

        var chartTask = apiClient.GetConsumptionAnalyticsAsync(
            scope: "user",
            scopeId: demoUser.UserId,
            meterId: selectedMeterId,
            timeRange: selectedRange,
            from: from,
            to: to,
            cancellationToken: cancellationToken);

        var readingsTask = apiClient.GetMeterReadingsPagedAsync(
            new MeterReadingPagedApiQuery
            {
                UserId = demoUser.UserId,
                MeterId = selectedMeterId,
                From = from,
                To = to,
                Page = currentPage,
                PageSize = DefaultPageSize,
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
            ? BuildPagination(demoUser.UserId, selectedMeterId, selectedRange, from, to, readingsResult.Value)
            : null;

        return View(new EndUserMeterDataViewModel
        {
            UserId = demoUser.UserId,
            CustomerName = demoUser.FullName,
            SelectedMeterId = selectedMeterId,
            SelectedTimeRange = selectedRange,
            FromDate = from,
            ToDate = to,
            Header = header,
            MeterOptions = meterOptions,
            ShowMeterColumn = showMeterColumn,
            ChartCard = BuildChartCard(selectedRange, chartResult.Value),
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

    private static ChartCardViewModel BuildChartCard(string selectedRange, ChartSeriesApiResponse? chart)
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

    private PaginationViewModel? BuildPagination(
        int userId,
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
                Url: BuildMeterDataUrl(userId, meterId, timeRange, from, to, p),
                IsCurrent: p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            CurrentPage: paged.Page,
            PageSize: paged.PageSize,
            TotalRecords: paged.TotalCount,
            Links: links,
            PreviousUrl: paged.HasPrevious ? BuildMeterDataUrl(userId, meterId, timeRange, from, to, paged.Page - 1) : null,
            NextUrl: paged.HasNext ? BuildMeterDataUrl(userId, meterId, timeRange, from, to, paged.Page + 1) : null);
    }

    private string BuildMeterDataUrl(
        int userId,
        int? meterId,
        string timeRange,
        DateOnly? from,
        DateOnly? to,
        int page)
        => Url.Action("MeterData", "EndUserMeterData", new
        {
            userId,
            meterId,
            timeRange,
            from = from?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            to = to?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            page,
        }) ?? $"/user/meter-data?userId={userId}&timeRange={timeRange}&page={page}";

    private static EndUserMeterDataViewModel BuildErrorModel(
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
            ChartCard = BuildChartCard(selectedRange, null),
            ErrorMessage = errorMessage,
            Navigation = navigation,
        };

    private static string NormalizeTimeRange(string? timeRange) =>
        timeRange?.Trim().ToLowerInvariant() switch
        {
            "day" => "Day",
            "month" => "Month",
            _ => "Week",
        };

    private static string FormatIstDateTime(DateTime utcTime)
    {
        var normalizedUtc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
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
