using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class MeterWriteService(
    MdmsDbContext dbContext,
    UserManager<User> userManager,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter) : IMeterWriteService
{
    public async Task<MutationResult<MeterDto>> CreateAsync(
        CreateMeterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!actor.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }

        var effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor, request.ZoneId);
        var meterNumber = request.MeterNumber.Trim();

        var normalizedStatus = NormalizeMeterStatus(request.Status, allowPending: true);
        if (normalizedStatus is null)
        {
            return MutationResult<MeterDto>.ValidationError(
                nameof(request.Status),
                "Meter status must be 'Active', 'Pending', or 'Deactivated'.");
        }

        var duplicateNumber = await dbContext.Meters
            .AsNoTracking()
            .AnyAsync(m => EF.Functions.ILike(m.MeterNumber, meterNumber), cancellationToken);
        if (duplicateNumber)
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(actor.UserId, "Meter.Create", $"MeterNumber:{meterNumber}", "Rejected", "Duplicate meter number."),
                cancellationToken);
            return MutationResult<MeterDto>.Conflict(
                "duplicate_meter_number",
                "Duplicate meter number.",
                "A meter with this meter number already exists.",
                new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    [nameof(request.MeterNumber)] = ["A meter with this meter number already exists."]
                });
        }

        var ownerCheck = await ValidateOwnerAndZoneAsync(request.OwnerUserId, effectiveZoneId, cancellationToken);
        if (!ownerCheck.Succeeded)
        {
            return ownerCheck;
        }

        var meter = new Meter
        {
            MeterNumber = meterNumber,
            OwnerUserId = request.OwnerUserId,
            ZoneId = effectiveZoneId,
            Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim(),
            Latitude = request.Latitude,
            Longitude = request.Longitude,
            InstalledDate = request.InstalledDate,
            TariffCategory = string.IsNullOrWhiteSpace(request.TariffCategory) ? null : request.TariffCategory.Trim(),
            Status = normalizedStatus,
            LastReading = request.LastReading ?? 0m
        };

        dbContext.Meters.Add(meter);
        await dbContext.SaveChangesAsync(cancellationToken);

        await auditWriter.WriteIndependentAsync(
            new AuditEntry(
                actor.UserId,
                "Meter.Create",
                $"Meter:{meter.MeterId}",
                "Success",
                $"Created meter '{meter.MeterNumber}' for owner {meter.OwnerUserId} in zone {meter.ZoneId}."),
            cancellationToken);

        return MutationResult<MeterDto>.Ok(ToDto(meter));
    }

    public async Task<MutationResult<MeterDto>> UpdateAsync(
        int meterId,
        UpdateMeterRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireAdminOrZoneAdmin();

        var meter = await dbContext.Meters.FirstOrDefaultAsync(m => m.MeterId == meterId, cancellationToken);
        if (meter is null)
        {
            return MutationResult<MeterDto>.NotFound("Meter not found.");
        }

        if (actor.IsZoneAdmin)
        {
            var actorZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
            if (meter.ZoneId != actorZoneId)
            {
                return MutationResult<MeterDto>.NotFound("Meter not found.");
            }

            if (request.ZoneId != actorZoneId)
            {
                return MutationResult<MeterDto>.Forbidden(
                    "Zone administrators cannot move meters to another zone.");
            }
        }

        var meterNumber = request.MeterNumber.Trim();
        var duplicateNumber = await dbContext.Meters
            .AsNoTracking()
            .AnyAsync(m => m.MeterId != meterId && EF.Functions.ILike(m.MeterNumber, meterNumber), cancellationToken);
        if (duplicateNumber)
        {
            return MutationResult<MeterDto>.Conflict(
                "duplicate_meter_number",
                "Duplicate meter number.",
                "A meter with this meter number already exists.",
                new Dictionary<string, string[]>(StringComparer.OrdinalIgnoreCase)
                {
                    [nameof(request.MeterNumber)] = ["A meter with this meter number already exists."]
                });
        }

        var ownerCheck = await ValidateOwnerAndZoneAsync(request.OwnerUserId, request.ZoneId, cancellationToken);
        if (!ownerCheck.Succeeded)
        {
            return ownerCheck;
        }

        meter.MeterNumber = meterNumber;
        meter.OwnerUserId = request.OwnerUserId;
        meter.ZoneId = request.ZoneId;
        meter.Address = string.IsNullOrWhiteSpace(request.Address) ? null : request.Address.Trim();
        meter.Latitude = request.Latitude;
        meter.Longitude = request.Longitude;
        meter.InstalledDate = request.InstalledDate;
        meter.TariffCategory = string.IsNullOrWhiteSpace(request.TariffCategory) ? null : request.TariffCategory.Trim();
        if (request.LastReading.HasValue)
        {
            meter.LastReading = request.LastReading.Value;
        }

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "Meter.Update",
            $"Meter:{meter.MeterId}",
            "Success",
            $"Updated meter '{meter.MeterNumber}' (Owner={meter.OwnerUserId}, Zone={meter.ZoneId})."));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The meter record was modified by another request.", ex);
        }

        return MutationResult<MeterDto>.Ok(ToDto(meter));
    }

    public async Task<MutationResult<MeterDto>> UpdateStatusAsync(
        int meterId,
        UpdateMeterStatusRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = RequireAdminOrZoneAdmin();

        var normalizedStatus = NormalizeMeterStatus(request.Status, allowPending: false);
        if (normalizedStatus is null)
        {
            return MutationResult<MeterDto>.ValidationError(
                nameof(request.Status),
                "Meter status must be 'Active' or 'Deactivated'.");
        }

        var meter = await dbContext.Meters.FirstOrDefaultAsync(m => m.MeterId == meterId, cancellationToken);
        if (meter is null)
        {
            return MutationResult<MeterDto>.NotFound("Meter not found.");
        }

        if (actor.IsZoneAdmin)
        {
            var actorZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(actor);
            if (meter.ZoneId != actorZoneId)
            {
                return MutationResult<MeterDto>.NotFound("Meter not found.");
            }
        }

        if (normalizedStatus == "Active")
        {
            var zoneStatus = await dbContext.Zones
                .AsNoTracking()
                .Where(z => z.ZoneId == meter.ZoneId)
                .Select(z => z.Status)
                .FirstOrDefaultAsync(cancellationToken);
            if (!string.Equals(zoneStatus, "Active", StringComparison.OrdinalIgnoreCase))
            {
                return MutationResult<MeterDto>.Conflict(
                    "zone_inactive",
                    "Zone inactive.",
                    "Cannot activate a meter in a deactivated zone.");
            }

            var ownerStatus = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == meter.OwnerUserId)
                .Select(u => u.Status)
                .FirstOrDefaultAsync(cancellationToken);
            if (string.Equals(ownerStatus, "Deactivated", StringComparison.OrdinalIgnoreCase))
            {
                return MutationResult<MeterDto>.Conflict(
                    "owner_inactive",
                    "Owner deactivated.",
                    "Cannot activate a meter whose owner account is deactivated.");
            }
        }

        meter.Status = normalizedStatus;
        var action = normalizedStatus == "Active" ? "Meter.Activate" : "Meter.Deactivate";
        auditWriter.Add(new AuditEntry(
            actor.UserId,
            action,
            $"Meter:{meter.MeterId}",
            "Success",
            $"Set meter '{meter.MeterNumber}' status to {normalizedStatus}."));

        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The meter record was modified by another request.", ex);
        }

        return MutationResult<MeterDto>.Ok(ToDto(meter));
    }

    private CurrentUserContext RequireAdminOrZoneAdmin()
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin && !currentUser.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }
        return currentUser;
    }

    private async Task<MutationResult<MeterDto>> ValidateOwnerAndZoneAsync(
        int ownerUserId,
        int zoneId,
        CancellationToken cancellationToken)
    {
        var zone = await dbContext.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == zoneId)
            .Select(z => new { z.ZoneId, z.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (zone is null)
        {
            return MutationResult<MeterDto>.NotFound("Zone not found.");
        }

        if (!string.Equals(zone.Status, "Active", StringComparison.OrdinalIgnoreCase))
        {
            return MutationResult<MeterDto>.Conflict(
                "zone_inactive",
                "Zone inactive.",
                "Cannot assign a meter to a deactivated zone.");
        }

        var owner = await dbContext.Users
            .AsNoTracking()
            .FirstOrDefaultAsync(u => u.Id == ownerUserId, cancellationToken);
        if (owner is null)
        {
            return MutationResult<MeterDto>.ValidationError(
                nameof(CreateMeterRequest.OwnerUserId),
                "Selected meter owner does not exist.");
        }

        if (string.Equals(owner.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
        {
            return MutationResult<MeterDto>.Conflict(
                "owner_inactive",
                "Owner deactivated.",
                "Cannot assign a meter to a deactivated customer account.");
        }

        var roles = await userManager.GetRolesAsync(owner);
        if (roles.Count != 1 || roles[0] != MdmsRoles.Consumer)
        {
            return MutationResult<MeterDto>.ValidationError(
                nameof(CreateMeterRequest.OwnerUserId),
                "Meter owner must be a Consumer account.");
        }

        if (owner.ZoneId != zoneId)
        {
            return MutationResult<MeterDto>.ValidationError(
                nameof(CreateMeterRequest.OwnerUserId),
                "Meter owner must belong to the same zone as the meter.");
        }

        return MutationResult<MeterDto>.Ok(default!);
    }

    private static string? NormalizeMeterStatus(string? status, bool allowPending)
    {
        if (string.IsNullOrWhiteSpace(status)) return null;
        var trimmed = status.Trim();
        if (string.Equals(trimmed, "Active", StringComparison.OrdinalIgnoreCase)) return "Active";
        if (string.Equals(trimmed, "Deactivated", StringComparison.OrdinalIgnoreCase)) return "Deactivated";
        if (allowPending && string.Equals(trimmed, "Pending", StringComparison.OrdinalIgnoreCase)) return "Pending";
        return null;
    }

    private static MeterDto ToDto(Meter meter)
        => new(
            meter.MeterId,
            meter.MeterNumber,
            meter.OwnerUserId,
            meter.ZoneId,
            meter.Address,
            meter.Status,
            meter.InstalledDate,
            meter.TariffCategory,
            meter.LastReading,
            meter.Latitude,
            meter.Longitude);
}
