using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Navigation;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

public sealed class EndUserAlertsController(IMdmsApiClient apiClient) : Controller
{
    private const int DefaultPageSize = 10;
    private static readonly CultureInfo IndianCulture = CultureInfo.GetCultureInfo("en-IN");
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    [HttpGet("/user/alerts")]
    public async Task<IActionResult> Alerts(
        int? userId,
        string? filter = null,
        int page = 1,
        CancellationToken cancellationToken = default)
    {
        ViewData["Title"] = "Alerts & Notifications";

        var selectedFilter = NormalizeFilter(filter);
        var currentPage = Math.Max(1, page);

        if (userId is <= 0)
        {
            return View(BuildErrorModel(
                selectedFilter,
                "Choose a valid consumer identity to view alerts and notifications."));
        }

        UserApiResponse? demoUser;
        if (userId is > 0)
        {
            var userResult = await apiClient.GetUserAsync(userId.Value, cancellationToken);
            demoUser = userResult.Value;

            if (!userResult.IsSuccess && demoUser is null)
            {
                return View(BuildErrorModel(
                    selectedFilter,
                    userResult.ErrorMessage ?? "The requested consumer identity was not found."));
            }
        }
        else
        {
            var usersResult = await apiClient.GetUsersAsync(cancellationToken);
            if (!usersResult.IsSuccess)
            {
                return View(BuildErrorModel(
                    selectedFilter,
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
                    selectedFilter,
                    "No consumer identities are available to preview."));
            }
        }

        if (demoUser is null)
        {
            return View(BuildErrorModel(
                selectedFilter,
                "The requested consumer identity was not found."));
        }

        var navigation = RoleNavigationCatalog.Create(demoUser, "alerts");
        ViewData["DemoUserId"] = demoUser.UserId;
        ViewData["RoleNavigation"] = navigation;

        var header = new PageHeaderViewModel(
            Title: "Alerts & notifications",
            Subtitle: $"Billing reminders, meter activity, and service updates for {demoUser.FullName}.",
            Eyebrow: navigation?.RoleLabel ?? "End-user",
            ActionLabel: "Back to dashboard",
            ActionUrl: Url.Action("Dashboard", "EndUserDashboard", new { userId = demoUser.UserId }));

        if (!string.Equals(demoUser.Role, "Consumer", StringComparison.OrdinalIgnoreCase))
        {
            return View(new EndUserAlertsViewModel
            {
                UserId = demoUser.UserId,
                CustomerName = demoUser.FullName,
                SelectedFilter = selectedFilter,
                Header = header,
                ErrorMessage = "Alerts & Notifications is available only for Consumer demo identities.",
                Navigation = navigation,
            });
        }

        var listTask = apiClient.GetNotificationsPagedAsync(
            new NotificationPagedApiQuery
            {
                UserId = demoUser.UserId,
                IsRead = selectedFilter == "Unread" ? false : null,
                Page = currentPage,
                PageSize = DefaultPageSize,
                SortBy = "createdAt",
                SortDir = "desc",
            },
            cancellationToken);

        var unreadCountTask = apiClient.GetNotificationsPagedAsync(
            new NotificationPagedApiQuery
            {
                UserId = demoUser.UserId,
                IsRead = false,
                Page = 1,
                PageSize = 1,
            },
            cancellationToken);

        await Task.WhenAll(listTask, unreadCountTask);
        var listResult = await listTask;
        var unreadResult = await unreadCountTask;

        if (!listResult.IsSuccess || listResult.Value is null)
        {
            return View(new EndUserAlertsViewModel
            {
                UserId = demoUser.UserId,
                CustomerName = demoUser.FullName,
                SelectedFilter = selectedFilter,
                AllFilterUrl = BuildAlertsUrl(demoUser.UserId, "All", 1),
                UnreadFilterUrl = BuildAlertsUrl(demoUser.UserId, "Unread", 1),
                Header = header,
                ErrorMessage = listResult.ErrorMessage ?? "Notifications could not be loaded.",
                Navigation = navigation,
            });
        }

        var paged = listResult.Value;
        var unreadCount = unreadResult.Value?.TotalCount ?? paged.Items.Count(n => !n.IsRead);

        var items = paged.Items
            .Select(n => new EndUserNotificationItemViewModel(
                NotificationId: n.NotificationId,
                Title: n.Title,
                Message: string.IsNullOrWhiteSpace(n.Message) ? "No additional details." : n.Message,
                TypeLabel: FormatTypeLabel(n.Type),
                IconKey: ResolveIconKey(n.Type),
                IsRead: n.IsRead,
                CreatedAtLabel: FormatIstDateTime(n.CreatedAt),
                CreatedAtIso: n.CreatedAt?.ToString("O", CultureInfo.InvariantCulture)))
            .ToArray();

        return View(new EndUserAlertsViewModel
        {
            UserId = demoUser.UserId,
            CustomerName = demoUser.FullName,
            SelectedFilter = selectedFilter,
            UnreadCount = unreadCount,
            TotalCount = paged.TotalCount,
            AllFilterUrl = BuildAlertsUrl(demoUser.UserId, "All", 1),
            UnreadFilterUrl = BuildAlertsUrl(demoUser.UserId, "Unread", 1),
            Header = header,
            Items = items,
            Pagination = BuildPagination(demoUser.UserId, selectedFilter, paged),
            Navigation = navigation,
        });
    }

    private PaginationViewModel? BuildPagination(
        int userId,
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
                Url: BuildAlertsUrl(userId, filter, p),
                IsCurrent: p == paged.Page))
            .ToArray();

        return new PaginationViewModel(
            CurrentPage: paged.Page,
            PageSize: paged.PageSize,
            TotalRecords: paged.TotalCount,
            Links: links,
            PreviousUrl: paged.HasPrevious ? BuildAlertsUrl(userId, filter, paged.Page - 1) : null,
            NextUrl: paged.HasNext ? BuildAlertsUrl(userId, filter, paged.Page + 1) : null);
    }

    private string BuildAlertsUrl(int userId, string filter, int page)
        => Url.Action("Alerts", "EndUserAlerts", new
        {
            userId,
            filter = filter == "All" ? null : filter,
            page,
        }) ?? $"/user/alerts?userId={userId}&page={page}";

    private static EndUserAlertsViewModel BuildErrorModel(string selectedFilter, string errorMessage) =>
        new()
        {
            SelectedFilter = selectedFilter,
            ErrorMessage = errorMessage,
        };

    private static string NormalizeFilter(string? filter) =>
        string.Equals(filter?.Trim(), "unread", StringComparison.OrdinalIgnoreCase)
            ? "Unread"
            : "All";

    private static string ResolveIconKey(string? type)
    {
        var value = type?.Trim().ToLowerInvariant() ?? string.Empty;
        if (value.Contains("bill")) return "credit-card";
        if (value.Contains("payment")) return "check-circle";
        if (value.Contains("maintenance")) return "wrench";
        if (value.Contains("consumption") || value.Contains("usage")) return "zap";
        return "gauge";
    }

    private static string FormatTypeLabel(string? type) =>
        type?.Trim() switch
        {
            "HighConsumption" => "High consumption",
            null or "" => "Update",
            var t => t,
        };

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
