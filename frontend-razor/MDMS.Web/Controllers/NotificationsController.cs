using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.Web.Controllers;

[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
[Route("notifications")]
public sealed class NotificationsController(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor) : Controller
{
    [HttpGet("header")]
    public async Task<IActionResult> HeaderSummary(CancellationToken cancellationToken = default)
    {
        var unreadTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);
        var latestTask = apiClient.GetLatestNotificationsAsync(10, cancellationToken);
        await Task.WhenAll(unreadTask, latestTask);

        if (!unreadTask.Result.IsSuccess && !latestTask.Result.IsSuccess)
        {
            return StatusCode(
                unreadTask.Result.StatusCode ?? StatusCodes.Status502BadGateway,
                new { error = unreadTask.Result.ErrorMessage ?? "Notifications could not be loaded." });
        }

        var unreadCount = unreadTask.Result.Value?.UnreadCount ?? 0;
        var config = await currentUserAccessor.GetClientConfigurationAsync(apiClient, cancellationToken);
        var timeZone = ResolveTimeZone(config.TimeZone);
        var items = (latestTask.Result.Value ?? [])
            .Select(dto => RoleNavigationCatalog.ToNotificationItem(dto, timeZone))
            .ToArray();

        return Json(new { unreadCount, items });
    }

    [HttpPost("{id:int}/read")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkRead(
        int id,
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var result = await apiClient.MarkNotificationReadAsync(id, cancellationToken);
        if (IsJsonPreferred())
        {
            if (!result.IsSuccess || result.Value is null)
            {
                return StatusCode(
                    result.StatusCode ?? StatusCodes.Status400BadRequest,
                    new { error = result.ErrorMessage ?? "Could not mark notification as read." });
            }

            return Json(new
            {
                unreadCount = result.Value.UnreadCount,
                notification = RoleNavigationCatalog.ToNotificationItem(result.Value.Notification,
                    ResolveTimeZone((await currentUserAccessor.GetClientConfigurationAsync(apiClient, cancellationToken)).TimeZone)),
            });
        }

        return Redirect(ResolveSafeRedirect(returnUrl));
    }

    private static TimeZoneInfo ResolveTimeZone(string timeZoneId)
    {
        try { return TimeZoneInfo.FindSystemTimeZoneById(timeZoneId); }
        catch (TimeZoneNotFoundException) { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
        catch (InvalidTimeZoneException) { return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata"); }
    }

    [HttpPost("read-all")]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarkAllRead(
        string? returnUrl = null,
        CancellationToken cancellationToken = default)
    {
        var result = await apiClient.MarkAllNotificationsReadAsync(cancellationToken);
        if (IsJsonPreferred())
        {
            if (!result.IsSuccess || result.Value is null)
            {
                return StatusCode(
                    result.StatusCode ?? StatusCodes.Status400BadRequest,
                    new { error = result.ErrorMessage ?? "Could not mark all notifications as read." });
            }

            return Json(new
            {
                unreadCount = result.Value.UnreadCount,
                markedCount = result.Value.MarkedCount,
            });
        }

        return Redirect(ResolveSafeRedirect(returnUrl));
    }

    private bool IsJsonPreferred()
        => string.Equals(Request.Headers["X-MDMS-Notification-Partial"], "1", StringComparison.Ordinal)
           || Request.Headers.Accept.Any(a => a?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true);

    private string ResolveSafeRedirect(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
        {
            return returnUrl;
        }

        return currentUserAccessor.Role switch
        {
            MdmsRoles.Consumer => Url.Action("Dashboard", "EndUser") ?? "/user/dashboard",
            MdmsRoles.ZoneAdmin => Url.Action("Dashboard", "Zone") ?? "/Zone/Dashboard",
            MdmsRoles.EnterpriseAdmin => Url.Action("Dashboard", "Enterprise") ?? "/Enterprise/Dashboard",
            _ => "/",
        };
    }
}
