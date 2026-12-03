namespace MDMS.Web.ViewModels;

public sealed record NavigationItemViewModel(
    string Key,
    string Label,
    string Icon,
    string? Badge = null,
    string? Controller = null,
    string? Action = null);

public sealed record NavigationGroupViewModel(
    string Section,
    IReadOnlyList<NavigationItemViewModel> Items);

public sealed record NotificationItemViewModel(string Title, string Meta, string Tone);

public sealed record RoleNavigationViewModel(
    int DemoUserId,
    string DemoUserName,
    string Role,
    string RoleLabel,
    string RoleSubtitle,
    int? ZoneId,
    IReadOnlyList<NavigationGroupViewModel> Groups,
    IReadOnlyList<NavigationItemViewModel> Items,
    string ActiveKey,
    IReadOnlyList<NotificationItemViewModel> Notifications,
    int UnreadCount);
