using MDMS.Application.Security;
using MDMS.Domain.Entities;

namespace MDMS.Infrastructure.Persistence;

/// <summary>
/// Canonical default role-permissions matrix seeded for Phase 3 enterprise policy governance.
/// </summary>
public static class RolePermissionDefaults
{
    public static IReadOnlyList<(string RoleName, string PermissionKey, bool IsGranted)> Entries =>
        RolePermissionCatalog.DefaultEntries;

    public static List<RolePermission> CreateAll(DateTime nowUtc) =>
        Entries.Select(e => new RolePermission
        {
            RoleName = e.RoleName,
            PermissionKey = e.PermissionKey,
            IsGranted = e.IsGranted,
            UpdatedAtUtc = nowUtc
        }).ToList();
}
