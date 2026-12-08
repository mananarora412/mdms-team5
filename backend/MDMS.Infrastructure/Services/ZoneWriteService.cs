using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class ZoneWriteService(
    MdmsDbContext dbContext,
    UserManager<User> userManager,
    IAccountProvisioningService accountProvisioningService,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter,
    TimeProvider timeProvider) : IZoneWriteService
{
    public async Task<MutationResult<ZoneMutationResponse>> CreateAsync(
        CreateZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireEnterpriseAdmin();

        if (request.AdminUserId.HasValue && request.NewAdmin is not null)
        {
            return MutationResult<ZoneMutationResponse>.ValidationError(
                nameof(request.AdminUserId),
                "Provide either AdminUserId or NewAdmin, not both.");
        }

        var zoneName = request.ZoneName.Trim();
        var duplicateExists = await dbContext.Zones
            .AsNoTracking()
            .AnyAsync(z => EF.Functions.ILike(z.ZoneName, zoneName), cancellationToken);
        if (duplicateExists)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(actor.UserId, "Zone.Create", $"ZoneName:{zoneName}", "Rejected", "Duplicate zone name."),
                cancellationToken);
            return MutationResult<ZoneMutationResponse>.Conflict(
                "duplicate_zone_name",
                "Duplicate zone name.",
                "A zone with this name already exists.",
                new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    [nameof(request.ZoneName)] = ["A zone with this name already exists."]
                });
        }

        User? existingAdmin = null;
        if (request.AdminUserId.HasValue)
        {
            var adminCheck = await ValidateZoneAdminCandidateAsync(request.AdminUserId.Value, cancellationToken);
            if (!adminCheck.Succeeded)
            {
                return MutationResult<ZoneMutationResponse>.Fail(
                    adminCheck.Error!.StatusCode,
                    adminCheck.Error.ErrorCode,
                    adminCheck.Error.Title,
                    adminCheck.Error.Detail,
                    adminCheck.Error.FieldErrors);
            }
            existingAdmin = adminCheck.Value!;
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var zone = new Zone
        {
            ZoneName = zoneName,
            Location = NormalizeOptional(request.Location),
            Pincode = NormalizeOptional(request.Pincode),
            Description = NormalizeOptional(request.Description),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            Status = "Active",
            CreatedAt = utcNow,
            AdminUserId = existingAdmin?.Id
        };

        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync(cancellationToken);

        dbContext.ZoneSettings.Add(ZoneSettingDefaults.CreateDefault(zone.ZoneId));

        if (existingAdmin is not null)
        {
            existingAdmin.ZoneId = zone.ZoneId;
            existingAdmin.UpdatedAt = utcNow;
        }

        string? deliveryStatus = null;
        string? deliveryMessage = null;

        if (request.NewAdmin is not null)
        {
            var provisionResult = await accountProvisioningService.ProvisionUserAsync(
                new ProvisionUserCommand(
                    request.NewAdmin.FullName,
                    request.NewAdmin.Email,
                    request.NewAdmin.Phone,
                    MdmsRoles.ZoneAdmin,
                    zone.ZoneId,
                    actor.UserId,
                    request.NewAdmin.ClientApp),
                cancellationToken);

            if (!provisionResult.Succeeded || provisionResult.Value is null)
            {
                await transaction.RollbackAsync(cancellationToken);
                return MutationResult<ZoneMutationResponse>.Fail(
                    provisionResult.Error!.StatusCode,
                    provisionResult.Error.ErrorCode,
                    provisionResult.Error.Title,
                    provisionResult.Error.Detail,
                    provisionResult.Error.FieldErrors);
            }

            zone.AdminUserId = provisionResult.Value.User.UserId;
            deliveryStatus = provisionResult.Value.EmailDeliveryStatus;
            deliveryMessage = provisionResult.Value.EmailDeliveryMessage;
        }

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "Zone.Create",
            $"Zone:{zone.ZoneId}",
            "Success",
            $"Created zone '{zone.ZoneName}' with AdminUserId={(zone.AdminUserId?.ToString() ?? "None")}."));

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return MutationResult<ZoneMutationResponse>.Ok(new ZoneMutationResponse(
            ToDto(zone),
            deliveryStatus,
            deliveryMessage));
    }

    public async Task<MutationResult<ZoneMutationResponse>> UpdateAsync(
        int zoneId,
        UpdateZoneRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireEnterpriseAdmin();

        var zone = await dbContext.Zones.FirstOrDefaultAsync(z => z.ZoneId == zoneId, cancellationToken);
        if (zone is null)
        {
            return MutationResult<ZoneMutationResponse>.NotFound("Zone not found.");
        }

        var zoneName = request.ZoneName.Trim();
        var duplicateExists = await dbContext.Zones
            .AsNoTracking()
            .AnyAsync(z => z.ZoneId != zoneId && EF.Functions.ILike(z.ZoneName, zoneName), cancellationToken);
        if (duplicateExists)
        {
            return MutationResult<ZoneMutationResponse>.Conflict(
                "duplicate_zone_name",
                "Duplicate zone name.",
                "A zone with this name already exists.",
                new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    [nameof(request.ZoneName)] = ["A zone with this name already exists."]
                });
        }

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        if (request.AdminUserId.HasValue && request.AdminUserId != zone.AdminUserId)
        {
            var adminCheck = await ValidateZoneAdminCandidateAsync(request.AdminUserId.Value, cancellationToken);
            if (!adminCheck.Succeeded)
            {
                return MutationResult<ZoneMutationResponse>.Fail(
                    adminCheck.Error!.StatusCode,
                    adminCheck.Error.ErrorCode,
                    adminCheck.Error.Title,
                    adminCheck.Error.Detail,
                    adminCheck.Error.FieldErrors);
            }

            var newAdmin = adminCheck.Value!;
            newAdmin.ZoneId = zone.ZoneId;
            newAdmin.UpdatedAt = utcNow;
        }

        zone.ZoneName = zoneName;
        zone.Location = NormalizeOptional(request.Location);
        zone.Pincode = NormalizeOptional(request.Pincode);
        zone.Description = NormalizeOptional(request.Description);
        zone.Latitude = request.Latitude;
        zone.Longitude = request.Longitude;
        zone.AdminUserId = request.AdminUserId;

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "Zone.Update",
            $"Zone:{zone.ZoneId}",
            "Success",
            $"Updated zone '{zone.ZoneName}'."));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The zone was modified by another request.", ex);
        }

        return MutationResult<ZoneMutationResponse>.Ok(new ZoneMutationResponse(ToDto(zone)));
    }

    public async Task<MutationResult<ZoneDeactivationImpactDto>> GetDeactivationImpactAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
    {
        _ = RequireEnterpriseAdmin();

        var zone = await dbContext.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == zoneId)
            .Select(z => new { z.ZoneId, z.ZoneName, z.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (zone is null)
        {
            return MutationResult<ZoneDeactivationImpactDto>.NotFound("Zone not found.");
        }

        var meterCounts = await dbContext.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == zoneId)
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Active = g.Count(m => m.Status == "Active"),
                Pending = g.Count(m => m.Status == "Pending"),
                Deactivated = g.Count(m => m.Status == "Deactivated")
            })
            .FirstOrDefaultAsync(cancellationToken);

        var activeUsers = await dbContext.Users
            .AsNoTracking()
            .CountAsync(u => u.ZoneId == zoneId && u.Status == "Active", cancellationToken);

        var consumerRoleId = await dbContext.Roles
            .AsNoTracking()
            .Where(r => r.Name == MdmsRoles.Consumer)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(cancellationToken);

        var activeConsumers = consumerRoleId == 0
            ? 0
            : await dbContext.Users
                .AsNoTracking()
                .CountAsync(u => u.ZoneId == zoneId
                    && u.Status == "Active"
                    && dbContext.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == consumerRoleId), cancellationToken);

        return MutationResult<ZoneDeactivationImpactDto>.Ok(new ZoneDeactivationImpactDto(
            zone.ZoneId,
            zone.ZoneName,
            zone.Status,
            meterCounts?.Total ?? 0,
            meterCounts?.Active ?? 0,
            meterCounts?.Pending ?? 0,
            meterCounts?.Deactivated ?? 0,
            activeUsers,
            activeConsumers));
    }

    public async Task<MutationResult<ZoneMutationResponse>> UpdateStatusAsync(
        int zoneId,
        UpdateZoneStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireEnterpriseAdmin();

        var normalizedStatus = NormalizeZoneStatus(request.Status);
        if (normalizedStatus is null)
        {
            return MutationResult<ZoneMutationResponse>.ValidationError(
                nameof(request.Status),
                "Zone status must be 'Active' or 'Deactivated'.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var zone = await dbContext.Zones.FirstOrDefaultAsync(z => z.ZoneId == zoneId, cancellationToken);
        if (zone is null)
        {
            return MutationResult<ZoneMutationResponse>.NotFound("Zone not found.");
        }

        var affectedMeters = 0;
        if (normalizedStatus == "Deactivated")
        {
            var metersToDeactivate = await dbContext.Meters
                .Where(m => m.ZoneId == zoneId && m.Status != "Deactivated")
                .ToListAsync(cancellationToken);

            foreach (var meter in metersToDeactivate)
            {
                meter.Status = "Deactivated";
            }

            affectedMeters = metersToDeactivate.Count;
        }

        zone.Status = normalizedStatus;
        var action = normalizedStatus == "Active" ? "Zone.Activate" : "Zone.Deactivate";
        auditWriter.Add(new AuditEntry(
            actor.UserId,
            action,
            $"Zone:{zone.ZoneId}",
            "Success",
            $"Set zone status to {normalizedStatus}. AffectedMeters={affectedMeters}."));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new ConcurrencyConflictException("The zone was modified by another request.", ex);
        }

        return MutationResult<ZoneMutationResponse>.Ok(new ZoneMutationResponse(
            ToDto(zone),
            AffectedMeterCount: affectedMeters));
    }

    private CurrentUserContext RequireEnterpriseAdmin()
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new ForbiddenAccessException();
        }
        return currentUser;
    }

    private async Task<MutationResult<User>> ValidateZoneAdminCandidateAsync(int adminUserId, CancellationToken cancellationToken)
    {
        var candidate = await dbContext.Users.FirstOrDefaultAsync(u => u.Id == adminUserId, cancellationToken);
        if (candidate is null)
        {
            return MutationResult<User>.NotFound("Assigned zone administrator user was not found.");
        }

        if (string.Equals(candidate.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            return MutationResult<User>.Conflict(
                "admin_inactive",
                "Administrator deactivated.",
                "Cannot assign a deactivated user as zone administrator.");
        }

        var roles = await userManager.GetRolesAsync(candidate);
        if (roles.Count != 1 || roles[0] != MdmsRoles.ZoneAdmin)
        {
            return MutationResult<User>.ValidationError(
                nameof(CreateZoneRequest.AdminUserId),
                "Assigned administrator must have the ZoneAdmin role.");
        }

        return MutationResult<User>.Ok(candidate);
    }

    private static string? NormalizeZoneStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        if (string.Equals(status.Trim(), "Active", StringComparison.OrdinalIgnoreCase)) return "Active";
        if (string.Equals(status.Trim(), "Deactivated", StringComparison.OrdinalIgnoreCase)) return "Deactivated";
        return null;
    }

    private static string? NormalizeOptional(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static ZoneDto ToDto(Zone zone)
        => new(zone.ZoneId, zone.ZoneName, zone.Location, zone.Pincode, zone.Description, zone.Status, zone.CreatedAt, zone.AdminUserId);
}
