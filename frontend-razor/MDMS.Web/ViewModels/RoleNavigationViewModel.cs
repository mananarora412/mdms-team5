namespace MDMS.Web.ViewModels;

public sealed record NavigationItemViewModel(string Key, string Label);

public sealed record RoleNavigationViewModel(
    int DemoUserId,
    string DemoUserName,
    string Role,
    string RoleLabel,
    int? ZoneId,
    IReadOnlyList<NavigationItemViewModel> Items,
    string ActiveKey);
