using MDMS.Domain.Constants;

namespace MDMS.Application.Security;

/// <summary>
/// Canonical permission key constants enforced across MDMS backend services and the Enterprise permissions matrix (M10.2).
/// </summary>
public static class RolePermissionKeys
{
    public const string BillingGenerate = "billing.generate";
    public const string BillingTariffManage = "billing.tariff.manage";
    public const string CommandsBulkSubmit = "commands.bulk.submit";
    public const string AlertsAcknowledge = "alerts.acknowledge";
    public const string AlertsResolve = "alerts.resolve";
    public const string PoliciesManage = "policies.manage";
    public const string PermissionsManage = "permissions.manage";
    public const string RetentionExecute = "retention.execute";
    public const string ReportsExport = "reports.export";
    public const string PaymentsPay = "payments.pay";
    public const string PaymentsHistoryView = "payments.history.view";
    public const string PaymentsReceiptDownload = "payments.receipt.download";
}

public sealed record RolePermissionRule(
    string RoleName,
    string PermissionKey,
    bool DefaultGranted,
    bool IsEditable,
    string? ProtectionReason = null);

public sealed record RolePermissionDefinition(
    string PermissionKey,
    string DisplayName,
    string Description,
    string Category,
    IReadOnlyList<RolePermissionRule> Rules);

/// <summary>
/// Centralized, authoritative role-permissions catalog defining supported role-permission combinations,
/// deterministic defaults, configurable capabilities, and immutable protection rules (M10.2).
/// </summary>
public static class RolePermissionCatalog
{
    private const string AdminLockoutReason =
        "Core Enterprise Admin governance permission cannot be revoked (prevents administrative lockout).";

    private const string EnterpriseOnlyReason =
        "Enterprise-only capability cannot be granted to ZoneAdmin (enforces immutable role boundary).";

    public static IReadOnlyList<string> SupportedRoles { get; } =
    [
        MdmsRoles.EnterpriseAdmin,
        MdmsRoles.ZoneAdmin,
        MdmsRoles.Consumer
    ];

    public static IReadOnlyList<RolePermissionDefinition> Definitions { get; } =
    [
        new(
            RolePermissionKeys.BillingGenerate,
            "Generate Monthly Bills",
            "Trigger manual monthly bill generation for active meters.",
            "Billing",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.BillingGenerate, true, true),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.BillingGenerate, false, false, EnterpriseOnlyReason)
            ]),
        new(
            RolePermissionKeys.BillingTariffManage,
            "Manage Tariff Settings",
            "Modify enterprise tariff mode (Slab or Fixed) and fixed tariff rate.",
            "Billing",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.BillingTariffManage, true, true),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.BillingTariffManage, false, false, EnterpriseOnlyReason)
            ]),
        new(
            RolePermissionKeys.CommandsBulkSubmit,
            "Submit Bulk Meter Commands",
            "Dispatch Ping Meter and Request Latest Reading bulk batches within authorized scope.",
            "Operations",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.CommandsBulkSubmit, true, true),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.CommandsBulkSubmit, true, true)
            ]),
        new(
            RolePermissionKeys.AlertsAcknowledge,
            "Acknowledge Alerts",
            "Transition Open alerts to Acknowledged within authorized scope.",
            "Operations",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.AlertsAcknowledge, true, true),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsAcknowledge, true, true)
            ]),
        new(
            RolePermissionKeys.AlertsResolve,
            "Resolve Alerts",
            "Transition Open or Acknowledged alerts to Resolved within authorized scope.",
            "Operations",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.AlertsResolve, true, true),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsResolve, true, true)
            ]),
        new(
            RolePermissionKeys.PoliciesManage,
            "Manage Enterprise Policies",
            "Update organization-wide retention, session timeout, localization, and notification policies.",
            "Governance",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.PoliciesManage, true, false, AdminLockoutReason),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.PoliciesManage, false, false, EnterpriseOnlyReason)
            ]),
        new(
            RolePermissionKeys.PermissionsManage,
            "Manage Role Permissions",
            "View and update the editable role-permissions matrix.",
            "Governance",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.PermissionsManage, true, false, AdminLockoutReason),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.PermissionsManage, false, false, EnterpriseOnlyReason)
            ]),
        new(
            RolePermissionKeys.RetentionExecute,
            "Execute Data Retention",
            "Trigger data and audit-log retention dry-runs or cleanup runs.",
            "Governance",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.RetentionExecute, true, true),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.RetentionExecute, false, false, EnterpriseOnlyReason)
            ]),
        new(
            RolePermissionKeys.ReportsExport,
            "Export Reports & Audit Logs",
            "Download CSV and PDF exports for authorized reports and audit logs.",
            "Reports",
            [
                new(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.ReportsExport, true, true),
                new(MdmsRoles.ZoneAdmin, RolePermissionKeys.ReportsExport, true, true),
                new(MdmsRoles.Consumer, RolePermissionKeys.ReportsExport, true, true)
            ]),
        new(
            RolePermissionKeys.PaymentsPay,
            "Pay Bills",
            "Initiate and complete bill payments for owned meters.",
            "Payments",
            [
                new(MdmsRoles.Consumer, RolePermissionKeys.PaymentsPay, true, true)
            ]),
        new(
            RolePermissionKeys.PaymentsHistoryView,
            "View Payment History",
            "Browse paged payment transaction history for owned bills.",
            "Payments",
            [
                new(MdmsRoles.Consumer, RolePermissionKeys.PaymentsHistoryView, true, true)
            ]),
        new(
            RolePermissionKeys.PaymentsReceiptDownload,
            "Download Payment Receipts",
            "View receipt metadata and download PDF payment receipts for succeeded payments.",
            "Payments",
            [
                new(MdmsRoles.Consumer, RolePermissionKeys.PaymentsReceiptDownload, true, true)
            ])
    ];

    private static readonly Dictionary<string, RolePermissionDefinition> DefinitionsByKey =
        Definitions.ToDictionary(d => d.PermissionKey, StringComparer.Ordinal);

    private static readonly Dictionary<(string RoleName, string PermissionKey), RolePermissionRule> RulesByPair =
        Definitions
            .SelectMany(d => d.Rules)
            .ToDictionary(r => (r.RoleName, r.PermissionKey));

    private static readonly Dictionary<string, IReadOnlyList<RolePermissionRule>> RulesByRole =
        SupportedRoles.ToDictionary(
            role => role,
            role => (IReadOnlyList<RolePermissionRule>)Definitions
                .SelectMany(d => d.Rules)
                .Where(r => string.Equals(r.RoleName, role, StringComparison.Ordinal))
                .ToList(),
            StringComparer.Ordinal);

    public static IReadOnlyList<(string RoleName, string PermissionKey, bool IsGranted)> DefaultEntries { get; } =
        Definitions
            .SelectMany(d => d.Rules)
            .Select(r => (r.RoleName, r.PermissionKey, r.DefaultGranted))
            .ToList();

    public static bool IsSupportedRole(string? roleName, out string canonicalRole)
    {
        if (!string.IsNullOrWhiteSpace(roleName))
        {
            var trimmed = roleName.Trim();
            foreach (var supported in SupportedRoles)
            {
                if (string.Equals(trimmed, supported, StringComparison.OrdinalIgnoreCase))
                {
                    canonicalRole = supported;
                    return true;
                }
            }
        }

        canonicalRole = string.Empty;
        return false;
    }

    public static bool TryGetDefinition(string? permissionKey, out RolePermissionDefinition definition)
    {
        if (!string.IsNullOrWhiteSpace(permissionKey))
        {
            var trimmed = permissionKey.Trim();
            if (DefinitionsByKey.TryGetValue(trimmed, out var found))
            {
                definition = found;
                return true;
            }
        }

        definition = null!;
        return false;
    }

    public static bool TryGetRule(string? roleName, string? permissionKey, out RolePermissionRule rule)
    {
        if (IsSupportedRole(roleName, out var canonicalRole) &&
            !string.IsNullOrWhiteSpace(permissionKey) &&
            RulesByPair.TryGetValue((canonicalRole, permissionKey.Trim()), out var found))
        {
            rule = found;
            return true;
        }

        rule = null!;
        return false;
    }

    public static IReadOnlyList<RolePermissionRule> GetRulesForRole(string roleName) =>
        IsSupportedRole(roleName, out var canonicalRole) && RulesByRole.TryGetValue(canonicalRole, out var rules)
            ? rules
            : [];
}
