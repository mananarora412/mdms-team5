using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Database-backed role-permission evaluator and Enterprise-only matrix management service (M10.2).
/// Scoped per request so permission changes take effect immediately on subsequent requests.
/// </summary>
public sealed class RolePermissionService(
    MdmsDbContext dbContext,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter,
    TimeProvider timeProvider,
    IRealtimeNotifier realtimeNotifier,
    ILogger<RolePermissionService> logger) : IRolePermissionEvaluator, IRolePermissionManagementService
{
    public async Task<bool> IsGrantedAsync(
        string roleName,
        string permissionKey,
        CancellationToken cancellationToken = default)
    {
        if (!RolePermissionCatalog.TryGetRule(roleName, permissionKey, out var rule))
        {
            return false;
        }

        if (!rule.IsEditable)
        {
            return rule.DefaultGranted;
        }

        var overrideEntry = await dbContext.RolePermissions
            .AsNoTracking()
            .Where(rp => rp.RoleName == rule.RoleName && rp.PermissionKey == rule.PermissionKey)
            .Select(rp => new { rp.IsGranted })
            .FirstOrDefaultAsync(cancellationToken);

        return overrideEntry?.IsGranted ?? rule.DefaultGranted;
    }

    public async Task EnsureGrantedAsync(
        CurrentUserContext user,
        string permissionKey,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (!await IsGrantedAsync(user.Role, permissionKey, cancellationToken))
        {
            throw new ForbiddenAccessException(
                $"Role '{user.Role}' is not permitted to perform '{permissionKey}'.",
                "permission_denied");
        }
    }

    public async Task<IReadOnlyDictionary<string, bool>> GetEffectivePermissionsAsync(
        string roleName,
        CancellationToken cancellationToken = default)
    {
        if (!RolePermissionCatalog.IsSupportedRole(roleName, out var canonicalRole))
        {
            return new Dictionary<string, bool>(StringComparer.Ordinal);
        }

        var rules = RolePermissionCatalog.GetRulesForRole(canonicalRole);
        var overrides = await dbContext.RolePermissions
            .AsNoTracking()
            .Where(rp => rp.RoleName == canonicalRole)
            .ToDictionaryAsync(rp => rp.PermissionKey, rp => rp.IsGranted, StringComparer.Ordinal, cancellationToken);

        var result = new Dictionary<string, bool>(rules.Count, StringComparer.Ordinal);
        foreach (var rule in rules)
        {
            result[rule.PermissionKey] = rule.IsEditable && overrides.TryGetValue(rule.PermissionKey, out var granted)
                ? granted
                : rule.DefaultGranted;
        }

        return result;
    }

    public async Task<RolePermissionMatrixDto> GetMatrixAsync(CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();
        if (!actor.IsEnterpriseAdmin)
        {
            throw new ForbiddenAccessException();
        }

        await EnsureGrantedAsync(actor, RolePermissionKeys.PermissionsManage, cancellationToken);
        return await BuildMatrixAsync(cancellationToken);
    }

    public async Task<MutationResult<RolePermissionMatrixDto>> UpdateMatrixAsync(
        UpdateRolePermissionsRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = currentUserService.GetRequiredUser();
        if (!actor.IsEnterpriseAdmin)
        {
            throw new ForbiddenAccessException();
        }

        await EnsureGrantedAsync(actor, RolePermissionKeys.PermissionsManage, cancellationToken);

        var errors = new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase);
        if (request.Permissions is null || request.Permissions.Count == 0)
        {
            errors[nameof(request.Permissions)] = ["At least one role permission update must be provided."];
            return MutationResult<RolePermissionMatrixDto>.ValidationErrors(errors);
        }

        var validatedItems = new List<(RolePermissionRule Rule, bool IsGranted)>(request.Permissions.Count);
        var seenPairs = new HashSet<(string RoleName, string PermissionKey)>();

        for (var i = 0; i < request.Permissions.Count; i++)
        {
            var item = request.Permissions[i];
            var fieldPrefix = $"{nameof(request.Permissions)}[{i}]";

            if (!RolePermissionCatalog.IsSupportedRole(item.RoleName, out var canonicalRole))
            {
                errors[$"{fieldPrefix}.{nameof(item.RoleName)}"] =
                    [$"Unknown role '{item.RoleName}'. Supported roles: {string.Join(", ", RolePermissionCatalog.SupportedRoles)}."];
                continue;
            }

            if (!RolePermissionCatalog.TryGetDefinition(item.PermissionKey, out var definition))
            {
                errors[$"{fieldPrefix}.{nameof(item.PermissionKey)}"] =
                    [$"Unknown permission key '{item.PermissionKey}'."];
                continue;
            }

            if (!RolePermissionCatalog.TryGetRule(canonicalRole, definition.PermissionKey, out var rule))
            {
                errors[fieldPrefix] =
                    [$"Permission '{definition.PermissionKey}' is not applicable to role '{canonicalRole}'."];
                continue;
            }

            if (!seenPairs.Add((rule.RoleName, rule.PermissionKey)))
            {
                errors[fieldPrefix] =
                    [$"Duplicate permission entry for ({rule.RoleName}, {rule.PermissionKey}) in request."];
                continue;
            }

            if (!rule.IsEditable && item.IsGranted != rule.DefaultGranted)
            {
                errors[fieldPrefix] =
                    [rule.ProtectionReason ?? $"Permission '{rule.PermissionKey}' for role '{rule.RoleName}' is protected."];
                continue;
            }

            validatedItems.Add((rule, item.IsGranted));
        }

        if (errors.Count > 0)
        {
            return MutationResult<RolePermissionMatrixDto>.ValidationErrors(errors);
        }

        var existingRows = await dbContext.RolePermissions
            .ToDictionaryAsync(rp => (rp.RoleName, rp.PermissionKey), cancellationToken);

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var changeSummaries = new List<string>();

        foreach (var (rule, isGranted) in validatedItems)
        {
            if (existingRows.TryGetValue((rule.RoleName, rule.PermissionKey), out var existing))
            {
                var previous = existing.IsGranted;
                if (previous != isGranted)
                {
                    existing.IsGranted = isGranted;
                    existing.UpdatedByUserId = actor.UserId;
                    existing.UpdatedAtUtc = nowUtc;
                    changeSummaries.Add($"{rule.RoleName}:{rule.PermissionKey}({previous}->{isGranted})");
                }
            }
            else
            {
                dbContext.RolePermissions.Add(new RolePermission
                {
                    RoleName = rule.RoleName,
                    PermissionKey = rule.PermissionKey,
                    IsGranted = isGranted,
                    UpdatedByUserId = actor.UserId,
                    UpdatedAtUtc = nowUtc
                });
                changeSummaries.Add($"{rule.RoleName}:{rule.PermissionKey}({rule.DefaultGranted}->{isGranted})");
            }
        }

        var details = changeSummaries.Count > 0
            ? $"Updated role permissions at {nowUtc:O}: {string.Join(", ", changeSummaries)}"
            : $"Verified role permissions at {nowUtc:O} with no effective changes.";

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "RolePermissions.Update",
            "RolePermissions",
            "Success",
            details.Length <= 500 ? details : details[..500]));

        await dbContext.SaveChangesAsync(cancellationToken);

        if (changeSummaries.Count > 0)
        {
            try
            {
                await realtimeNotifier.PublishInvalidationAsync(new RealtimeInvalidationEvent(
                    RealtimeConstants.EventTypes.PermissionsChanged,
                    RealtimeConstants.Scopes.Enterprise,
                    null,
                    null,
                    nowUtc,
                    Guid.NewGuid()), cancellationToken);
            }
            catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Role permissions were saved but the live invalidation could not be published; clients will refresh through their bounded fallback.");
            }
        }

        return MutationResult<RolePermissionMatrixDto>.Ok(await BuildMatrixAsync(cancellationToken));
    }

    private async Task<RolePermissionMatrixDto> BuildMatrixAsync(CancellationToken cancellationToken)
    {
        var rowsByPair = await dbContext.RolePermissions
            .AsNoTracking()
            .ToDictionaryAsync(rp => (rp.RoleName, rp.PermissionKey), cancellationToken);

        var catalogDtos = RolePermissionCatalog.Definitions
            .Select(d => new RolePermissionDefinitionDto(
                d.PermissionKey,
                d.DisplayName,
                d.Description,
                d.Category,
                d.Rules.Select(r => r.RoleName).ToList()))
            .ToList();

        var items = new List<RolePermissionMatrixItemDto>();
        foreach (var definition in RolePermissionCatalog.Definitions)
        {
            foreach (var rule in definition.Rules)
            {
                rowsByPair.TryGetValue((rule.RoleName, rule.PermissionKey), out var row);
                var effectiveGrant = rule.IsEditable && row is not null
                    ? row.IsGranted
                    : rule.DefaultGranted;

                items.Add(new RolePermissionMatrixItemDto(
                    PermissionId: row?.PermissionId,
                    RoleName: rule.RoleName,
                    PermissionKey: rule.PermissionKey,
                    DisplayName: definition.DisplayName,
                    Description: definition.Description,
                    Category: definition.Category,
                    IsGranted: effectiveGrant,
                    DefaultGranted: rule.DefaultGranted,
                    IsEditable: rule.IsEditable,
                    ProtectionReason: rule.ProtectionReason,
                    UpdatedByUserId: row?.UpdatedByUserId,
                    UpdatedAtUtc: row?.UpdatedAtUtc));
            }
        }

        return new RolePermissionMatrixDto(
            RolePermissionCatalog.SupportedRoles,
            catalogDtos,
            items);
    }
}
