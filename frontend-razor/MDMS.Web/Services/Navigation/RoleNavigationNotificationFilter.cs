using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Formatting;
using MDMS.Web.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MDMS.Web.Services.Navigation;

/// <summary>
/// Hydrates the shared header notifications and unread alert badge from the backend API
/// for every authenticated MVC page result across all roles.
/// </summary>
public sealed class RoleNavigationNotificationFilter(
    IMdmsApiClient apiClient,
    ICurrentUserAccessor currentUserAccessor,
    EnterpriseFormatting enterpriseFormatting) : IAsyncResultFilter, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (currentUserAccessor.IsAuthenticated)
        {
            await currentUserAccessor.GetClientConfigurationAsync(apiClient, context.HttpContext.RequestAborted);
        }
        await next();
    }

    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult viewResult
            && currentUserAccessor.IsAuthenticated
            && context.Controller is Controller controller)
        {
            var cancellationToken = context.HttpContext.RequestAborted;
            await currentUserAccessor.GetClientConfigurationAsync(apiClient, cancellationToken);
            var navigation = controller.ViewData["RoleNavigation"] as RoleNavigationViewModel
                ?? RoleNavigationCatalog.Create(currentUserAccessor.GetCurrentUser());

            if (navigation is not null)
            {
                var unreadTask = apiClient.GetUnreadNotificationCountAsync(cancellationToken);
                var latestTask = apiClient.GetLatestNotificationsAsync(10, cancellationToken);
                await Task.WhenAll(unreadTask, latestTask);

                var unreadCount = unreadTask.Result.IsSuccess && unreadTask.Result.Value is not null
                    ? unreadTask.Result.Value.UnreadCount
                    : navigation.UnreadCount;
                var latestNotifications = latestTask.Result.IsSuccess && latestTask.Result.Value is not null
                    ? latestTask.Result.Value
                    : null;

                var hydrated = RoleNavigationCatalog.WithNotifications(
                    navigation,
                    unreadCount,
                    latestNotifications,
                    enterpriseFormatting.TimeZone);

                controller.ViewData["RoleNavigation"] = hydrated;
                viewResult.ViewData["RoleNavigation"] = hydrated;
            }
        }

        await next();
    }
}
