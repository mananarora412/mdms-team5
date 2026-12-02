using MDMS.Web.Services.ApiClient;
using MDMS.Web.ViewModels;

namespace MDMS.Web.Services.Navigation;

public static class RoleNavigationCatalog
{
    private static readonly IReadOnlyList<NavigationItemViewModel> EndUserItems =
    [
        new("dashboard", "Dashboard"),
        new("bills", "Bills & Payments"),
        new("meter-data", "Meter Data"),
        new("alerts", "Alerts"),
    ];

    private static readonly IReadOnlyList<NavigationItemViewModel> ZoneAdminItems =
    [
        new("dashboard", "Dashboard"),
        new("meters", "Meter Management"),
        new("users", "User Management"),
        new("reports", "Reports & Analytics"),
        new("alerts", "Alerts"),
        new("settings", "Settings"),
    ];

    private static readonly IReadOnlyList<NavigationItemViewModel> EnterpriseItems =
    [
        new("dashboard", "Dashboard"),
        new("zones", "Zone Management"),
        new("meters", "Meter Management"),
        new("users", "User & Role Management"),
        new("reports", "Reports & Analytics"),
        new("alerts", "Alerts"),
        new("audit-logs", "Audit Logs"),
        new("settings", "Settings"),
    ];

    public static RoleNavigationViewModel? Create(
        UserApiResponse? identity,
        string? activeKey = null)
    {
        if (identity is null)
        {
            return null;
        }

        var (roleLabel, items) = identity.Role switch
        {
            "Consumer" => ("End-user", EndUserItems),
            "ZoneAdmin" => ("Zone Admin", ZoneAdminItems),
            "EnterpriseAdmin" => ("Enterprise Admin", EnterpriseItems),
            _ => (identity.Role, Array.Empty<NavigationItemViewModel>()),
        };

        if (items.Count == 0)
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
            roleLabel,
            identity.ZoneId,
            items,
            selectedKey);
    }
}
