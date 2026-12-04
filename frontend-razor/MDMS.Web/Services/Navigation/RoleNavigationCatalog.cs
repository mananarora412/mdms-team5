using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;

namespace MDMS.Web.Services.Navigation;

public static class RoleNavigationCatalog
{
    private static readonly IReadOnlyList<NavigationGroupViewModel> EndUserGroups =
    [
        new("My account",
        [
            new("dashboard", "Dashboard", "grid"),
            new("bills", "Bills & Payments", "file"),
            new("meter-data", "Meter Data", "gauge"),
            new("alerts", "Alerts", "bell", "2"),
        ]),
    ];

    private static readonly IReadOnlyList<NavigationGroupViewModel> ZoneAdminGroups =
    [
        new("Operations",
        [
            new("dashboard", "Dashboard", "grid", Controller: "Zone", Action: "Dashboard"),
            new("meters", "Meter Management", "gauge", Controller: "Zone", Action: "Meters"),
            new("users", "User Management", "users", Controller: "Zone", Action: "Users"),
        ]),
        new("Administration",
        [
            new("reports", "Reports & Analytics", "chart", Controller: "Zone", Action: "Reports"),
            new("alerts", "Alerts", "shield", "5", Controller: "Zone", Action: "Alerts"),
            new("settings", "Settings", "settings", Controller: "Zone", Action: "Settings"),
        ]),
    ];

    private static readonly IReadOnlyList<NavigationGroupViewModel> EnterpriseGroups =
    [
        new("Operations",
        [
            new("dashboard", "Dashboard", "grid", Controller: "Enterprise", Action: "Dashboard"),
            new("zones", "Zone Management", "map", Controller: "Enterprise", Action: "Zones"),
            new("meters", "Meter Management", "gauge", Controller: "Enterprise", Action: "Meters"),
        ]),
        new("Administration",
        [
            new("users", "User & Role Management", "users", Controller: "Enterprise", Action: "Users"),
            new("reports", "Reports & Analytics", "chart", Controller: "Enterprise", Action: "Reports"),
            new("alerts", "Alerts", "shield", "23", Controller: "Enterprise", Action: "Alerts"),
            new("audit-logs", "Audit Logs", "scroll", Controller: "Enterprise", Action: "AuditLogs"),
            new("settings", "Settings", "settings", Controller: "Enterprise", Action: "Settings"),
        ]),
    ];

    private static readonly IReadOnlyList<NotificationItemViewModel> EndUserNotifications =
    [
        new("November bill generated (₹2,486)", "Billing · today", "primary"),
        new("Planned maintenance, 28 Nov 10:00–13:00", "Mangalore Zone · yesterday", "warning"),
    ];

    private static readonly IReadOnlyList<NotificationItemViewModel> ZoneAdminNotifications =
    [
        new("High consumption alert on MNG-1042", "Mangalore · 14 min ago", "danger"),
        new("Inactive meter MNG-0881 (>24 h)", "Mangalore · 1 h ago", "warning"),
        new("Monthly zone readings compiled", "Mangalore · 3 h ago", "success"),
    ];

    private static readonly IReadOnlyList<NotificationItemViewModel> EnterpriseNotifications =
    [
        new("Critical alert in Mangalore zone", "Mangalore · 12 min ago", "danger"),
        new("Abnormal reading frequency in Surathkal", "Surathkal · 26 min ago", "danger"),
        new("Monthly billing cycle ready", "All zones · 1 h ago", "success"),
    ];

    public static RoleNavigationViewModel? Create(
        UserApiResponse? identity,
        string? activeKey = null)
    {
        if (identity is null)
        {
            return null;
        }

        (string RoleLabel, string RoleSubtitle, IReadOnlyList<NavigationGroupViewModel> Groups, IReadOnlyList<NotificationItemViewModel> Notifications) roleData = identity.Role switch
        {
            "Consumer" => ("End-user", "Customer Portal", EndUserGroups, EndUserNotifications),
            "ZoneAdmin" => ("Zone Admin", "Zone Administration", ZoneAdminGroups, ZoneAdminNotifications),
            "EnterpriseAdmin" => ("Enterprise", "Enterprise Administration", EnterpriseGroups, EnterpriseNotifications),
            _ => (identity.Role, identity.Role, Array.Empty<NavigationGroupViewModel>(), Array.Empty<NotificationItemViewModel>()),
        };
        var items = roleData.Groups.SelectMany(group => group.Items).ToArray();

        if (items.Length == 0)
        {
            return null;
        }

        var selectedKey = items.Any(item => item.Key == activeKey)
            ? activeKey!
            : items[0].Key;

        return new RoleNavigationViewModel(
            identity.UserId,
            identity.FullName,
            identity.Role,
            roleData.RoleLabel,
            roleData.RoleSubtitle,
            identity.ZoneId,
            roleData.Groups,
            items,
            selectedKey,
            roleData.Notifications,
            roleData.Notifications.Count);
    }
}
