namespace MDMS.Web.ViewModels;

public sealed class EndUserAlertsViewModel
{
    public int? UserId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public string SelectedFilter { get; init; } = "All";

    public int UnreadCount { get; init; }

    public int TotalCount { get; init; }

    public string AllFilterUrl { get; init; } = "/user/alerts";

    public string UnreadFilterUrl { get; init; } = "/user/alerts?filter=Unread";

    public PageHeaderViewModel Header { get; init; } = new(
        "Alerts & notifications",
        "Billing reminders, meter activity and service updates for your account.",
        "End-user");

    public IReadOnlyList<EndUserNotificationItemViewModel> Items { get; init; } = [];

    public PaginationViewModel? Pagination { get; init; }

    public string? ErrorMessage { get; init; }

    public RoleNavigationViewModel? Navigation { get; init; }
}

public sealed record EndUserNotificationItemViewModel(
    int NotificationId,
    string Title,
    string Message,
    string TypeLabel,
    string IconKey,
    bool IsRead,
    string CreatedAtLabel,
    string? CreatedAtIso,
    IReadOnlyList<EndUserNotificationDeliveryBadgeViewModel>? Deliveries = null);

public sealed record EndUserNotificationDeliveryBadgeViewModel(
    string ChannelLabel,
    string StatusLabel,
    string Tone,
    string? Tooltip = null);
