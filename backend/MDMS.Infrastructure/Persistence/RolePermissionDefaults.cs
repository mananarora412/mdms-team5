using MDMS.Domain.Constants;
using MDMS.Domain.Entities;

namespace MDMS.Infrastructure.Persistence;

/// <summary>
/// Canonical default role-permissions matrix seeded for Phase 3 enterprise policy governance.
/// </summary>
public static class RolePermissionDefaults
{
    public static IReadOnlyList<(string RoleName, string PermissionKey, bool IsGranted)> Entries { get; } =
    [
        // EnterpriseAdmin (full governance; core policy/permission keys are protected from self-revocation)
        (MdmsRoles.EnterpriseAdmin, "billing.generate", true),
        (MdmsRoles.EnterpriseAdmin, "billing.tariff.manage", true),
        (MdmsRoles.EnterpriseAdmin, "commands.bulk.submit", true),
        (MdmsRoles.EnterpriseAdmin, "alerts.acknowledge", true),
        (MdmsRoles.EnterpriseAdmin, "alerts.resolve", true),
        (MdmsRoles.EnterpriseAdmin, "policies.manage", true),
        (MdmsRoles.EnterpriseAdmin, "permissions.manage", true),
        (MdmsRoles.EnterpriseAdmin, "retention.execute", true),
        (MdmsRoles.EnterpriseAdmin, "reports.export", true),

        // ZoneAdmin (scoped to assigned ZoneId)
        (MdmsRoles.ZoneAdmin, "billing.generate", false),
        (MdmsRoles.ZoneAdmin, "billing.tariff.manage", false),
        (MdmsRoles.ZoneAdmin, "commands.bulk.submit", true),
        (MdmsRoles.ZoneAdmin, "alerts.acknowledge", true),
        (MdmsRoles.ZoneAdmin, "alerts.resolve", true),
        (MdmsRoles.ZoneAdmin, "policies.manage", false),
        (MdmsRoles.ZoneAdmin, "permissions.manage", false),
        (MdmsRoles.ZoneAdmin, "retention.execute", false),
        (MdmsRoles.ZoneAdmin, "reports.export", true),

        // Consumer (scoped to own records)
        (MdmsRoles.Consumer, "payments.pay", true),
        (MdmsRoles.Consumer, "payments.history.view", true),
        (MdmsRoles.Consumer, "payments.receipt.download", true),
        (MdmsRoles.Consumer, "reports.export", true)
    ];

    public static List<RolePermission> CreateAll(DateTime nowUtc) =>
        Entries.Select(e => new RolePermission
        {
            RoleName = e.RoleName,
            PermissionKey = e.PermissionKey,
            IsGranted = e.IsGranted,
            UpdatedAtUtc = nowUtc
        }).ToList();
}
