namespace MDMS.Application.Configuration;

/// <summary>
/// Named ASP.NET Core authorization policy constants used across MDMS controllers.
/// </summary>
public static class MdmsPolicies
{
    public const string EnterpriseAdminOnly = nameof(EnterpriseAdminOnly);
    public const string AdminOrZoneAdmin = nameof(AdminOrZoneAdmin);
    public const string ConsumerOnly = nameof(ConsumerOnly);
    public const string AuthenticatedUser = nameof(AuthenticatedUser);
}
