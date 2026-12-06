using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.ViewModels;

namespace MDMS.Web.Services.Navigation;

public static class RoleNavigationCatalog
{
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    private static readonly IReadOnlyList<NavigationGroupViewModel> EndUserGroups =
    [
        new("My account",
        [
            new("dashboard", "Dashboard", "grid", Controller: "EndUser", Action: "Dashboard"),
            new("bills", "Bills & Payments", "file", Controller: "EndUser", Action: "Bills"),
            new("meter-data", "Meter Data", "gauge", Controller: "EndUser", Action: "MeterData"),
            new("alerts", "Alerts", "bell", Controller: "EndUser", Action: "Alerts"),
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
            new("alerts", "Alerts", "shield", Controller: "Zone", Action: "Alerts"),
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
            new("alerts", "Alerts", "shield", Controller: "Enterprise", Action: "Alerts"),
            new("audit-logs", "Audit Logs", "scroll", Controller: "Enterprise", Action: "AuditLogs"),
            new("settings", "Settings", "settings", Controller: "Enterprise", Action: "Settings"),
        ]),
    ];

    public static RoleNavigationViewModel? Create(
        AuthUserApiResponse? identity,
        string? activeKey = null)
        => identity is null
            ? null
            : CreateCore(identity.UserId, identity.FullName, identity.Role, identity.ZoneId, identity.ZoneName, activeKey);

    public static RoleNavigationViewModel? Create(
        UserApiResponse? identity,
        string? activeKey = null)
        => identity is null
            ? null
            : CreateCore(identity.UserId, identity.FullName, identity.Role, identity.ZoneId, zoneName: null, activeKey);

    private static RoleNavigationViewModel? CreateCore(
        int userId,
        string fullName,
        string role,
        int? zoneId,
        string? zoneName,
        string? activeKey)
    {
        (string RoleLabel, string RoleSubtitle, IReadOnlyList<NavigationGroupViewModel> Groups) roleData = role switch
        {
            MdmsRoles.Consumer => ("End-user", "Customer Portal", EndUserGroups),
            MdmsRoles.ZoneAdmin => ("Zone Admin", "Zone Administration", ZoneAdminGroups),
            MdmsRoles.EnterpriseAdmin => ("Enterprise", "Enterprise Administration", EnterpriseGroups),
            _ => (role, role, Array.Empty<NavigationGroupViewModel>()),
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
            userId,
            fullName,
            role,
            roleData.RoleLabel,
            roleData.RoleSubtitle,
            zoneId,
            zoneName,
            roleData.Groups,
            items,
            selectedKey,
            Array.Empty<NotificationItemViewModel>(),
            0);
    }

    public static RoleNavigationViewModel? WithUnreadCount(
        RoleNavigationViewModel? navigation,
        int unreadCount)
        => WithNotifications(navigation, unreadCount, notifications: null);

    public static RoleNavigationViewModel? WithNotifications(
        RoleNavigationViewModel? navigation,
        int unreadCount,
        IReadOnlyList<NotificationApiResponse>? notifications)
    {
        if (navigation is null)
        {
            return null;
        }

        var normalizedCount = Math.Max(0, unreadCount);
        var badgeText = normalizedCount > 0 ? normalizedCount.ToString(CultureInfo.InvariantCulture) : null;
        var updatedGroups = navigation.Groups
            .Select(group => new NavigationGroupViewModel(
                group.Section,
                group.Items
                    .Select(item => item.Key == "alerts" ? item with { Badge = badgeText } : item)
                    .ToArray()))
            .ToArray();
        var updatedItems = updatedGroups.SelectMany(group => group.Items).ToArray();

        var mappedNotifications = notifications is null
            ? navigation.Notifications
            : notifications.Select(ToNotificationItem).ToArray();

        return navigation with
        {
            Groups = updatedGroups,
            Items = updatedItems,
            Notifications = mappedNotifications,
            UnreadCount = normalizedCount,
        };
    }

    public static NotificationItemViewModel ToNotificationItem(NotificationApiResponse dto)
    {
        var tone = dto.IsRead
            ? "muted"
            : ResolveTone(dto.Type);
        var timeText = FormatIstTime(dto.CreatedAt);
        var metaParts = new List<string>(2);
        if (!string.IsNullOrWhiteSpace(dto.Type))
        {
            metaParts.Add(dto.Type.Trim());
        }
        if (!string.IsNullOrWhiteSpace(timeText))
        {
            metaParts.Add(timeText);
        }

        return new NotificationItemViewModel(
            dto.Title,
            metaParts.Count > 0 ? string.Join(" · ", metaParts) : "Notification",
            tone,
            dto.NotificationId,
            dto.IsRead,
            string.IsNullOrWhiteSpace(dto.Message) ? null : dto.Message);
    }

    private static string ResolveTone(string? type)
    {
        var normalized = type?.Trim().ToLowerInvariant() ?? string.Empty;
        if (normalized.Contains("critical") || normalized.Contains("alert") || normalized.Contains("danger"))
        {
            return "danger";
        }
        if (normalized.Contains("warn") || normalized.Contains("inactive"))
        {
            return "warning";
        }
        if (normalized.Contains("success") || normalized.Contains("paid") || normalized.Contains("resolved"))
        {
            return "success";
        }
        return "primary";
    }

    private static string? FormatIstTime(DateTime? utcTimestamp)
    {
        if (utcTimestamp is null) return null;
        var utc = utcTimestamp.Value.Kind == DateTimeKind.Utc
            ? utcTimestamp.Value
            : DateTime.SpecifyKind(utcTimestamp.Value, DateTimeKind.Utc);
        var ist = TimeZoneInfo.ConvertTimeFromUtc(utc, IstTimeZone);
        return ist.ToString("dd MMM HH:mm", CultureInfo.InvariantCulture);
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
    }
}
