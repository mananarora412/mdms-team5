namespace MDMS.Domain.Constants;

/// <summary>
/// Authoritative MDMS role names managed via ASP.NET Core Identity.
/// Every user must have exactly one effective role from this set.
/// </summary>
public static class MdmsRoles
{
    public const string EnterpriseAdmin = "EnterpriseAdmin";
    public const string ZoneAdmin = "ZoneAdmin";
    public const string Consumer = "Consumer";

    public static readonly IReadOnlyList<string> All =
    [
        EnterpriseAdmin,
        ZoneAdmin,
        Consumer
    ];

    public static bool IsValid(string? role) =>
        !string.IsNullOrWhiteSpace(role) &&
        All.Contains(role, StringComparer.Ordinal);

    public static string? Normalize(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            return null;
        }

        return All.FirstOrDefault(r => string.Equals(r, role.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
