namespace MDMS.Web.Services.Auth;

public static class MdmsRoles
{
    public const string EnterpriseAdmin = "EnterpriseAdmin";
    public const string ZoneAdmin = "ZoneAdmin";
    public const string Consumer = "Consumer";

    public static bool IsValid(string? role) =>
        string.Equals(role, EnterpriseAdmin, StringComparison.Ordinal) ||
        string.Equals(role, ZoneAdmin, StringComparison.Ordinal) ||
        string.Equals(role, Consumer, StringComparison.Ordinal);
}

public static class MdmsPolicies
{
    public const string EnterpriseAdminOnly = nameof(EnterpriseAdminOnly);
    public const string ZoneAdminOnly = nameof(ZoneAdminOnly);
    public const string ConsumerOnly = nameof(ConsumerOnly);
    public const string AuthenticatedUser = nameof(AuthenticatedUser);
}

public static class MdmsClaimTypes
{
    public const string EffectivePermission = "mdms:permission";
    public const string ZoneId = "mdms:zone_id";
    public const string ZoneName = "mdms:zone_name";
    public const string Status = "mdms:status";
    public const string AutoLogoutMinutes = "mdms:auto_logout_minutes";
    public const string PreferredTheme = "mdms:preferred_theme";
    public const string PreferredLanguage = "mdms:preferred_language";
}
