using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

internal static class SearchPatternHelper
{
    public static string ToContainsPattern(string term)
    {
        var escaped = term
            .Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("%", "\\%", StringComparison.Ordinal)
            .Replace("_", "\\_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }

    public static bool IsDescending(string? sortDir, bool defaultDesc = false) =>
        string.IsNullOrWhiteSpace(sortDir)
            ? defaultDesc
            : string.Equals(sortDir.Trim(), "desc", StringComparison.OrdinalIgnoreCase);
}

public sealed class ZoneReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IZoneReadService
{
    public async Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var user = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Zones.AsNoTracking();

        if (user is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(user);
            query = query.Where(z => z.ZoneId == zoneId);
        }
        else if (user is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await query
            .OrderBy(z => z.ZoneId)
            .Select(z => new ZoneDto(z.ZoneId, z.ZoneName, z.Location, z.Pincode, z.Description, z.Status, z.CreatedAt, z.AdminUserId))
            .ToListAsync(cancellationToken);
    }

    public async Task<ZoneDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var user = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (user is { IsZoneAdmin: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedZoneId(user, id);
        }
        else if (user is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == id)
            .Select(z => new ZoneDto(z.ZoneId, z.ZoneName, z.Location, z.Pincode, z.Description, z.Status, z.CreatedAt, z.AdminUserId))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<PagedResult<ZoneListItemDto>> GetPagedAsync(
        ZonePagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var user = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!user.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        var baseQuery = context.Zones.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(z => EF.Functions.ILike(z.Status, status));
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(z =>
                EF.Functions.ILike(z.ZoneName, pattern)
                || (z.Location != null && EF.Functions.ILike(z.Location, pattern))
                || (z.Pincode != null && EF.Functions.ILike(z.Pincode, pattern))
                || (z.AdminUser != null && EF.Functions.ILike(z.AdminUser.FullName, pattern)));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "zonename" => desc
                ? baseQuery.OrderByDescending(z => z.ZoneName).ThenBy(z => z.ZoneId)
                : baseQuery.OrderBy(z => z.ZoneName).ThenBy(z => z.ZoneId),
            "location" => desc
                ? baseQuery.OrderByDescending(z => z.Location).ThenBy(z => z.ZoneId)
                : baseQuery.OrderBy(z => z.Location).ThenBy(z => z.ZoneId),
            "status" => desc
                ? baseQuery.OrderByDescending(z => z.Status).ThenBy(z => z.ZoneId)
                : baseQuery.OrderBy(z => z.Status).ThenBy(z => z.ZoneId),
            "metercount" => desc
                ? baseQuery.OrderByDescending(z => context.Meters.Count(m => m.ZoneId == z.ZoneId)).ThenBy(z => z.ZoneId)
                : baseQuery.OrderBy(z => context.Meters.Count(m => m.ZoneId == z.ZoneId)).ThenBy(z => z.ZoneId),
            "customercount" => desc
                ? baseQuery.OrderByDescending(z => context.Users.Count(u => u.ZoneId == z.ZoneId && context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)))).ThenBy(z => z.ZoneId)
                : baseQuery.OrderBy(z => context.Users.Count(u => u.ZoneId == z.ZoneId && context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)))).ThenBy(z => z.ZoneId),
            "createdat" => desc
                ? baseQuery.OrderByDescending(z => z.CreatedAt).ThenBy(z => z.ZoneId)
                : baseQuery.OrderBy(z => z.CreatedAt).ThenBy(z => z.ZoneId),
            _ => desc
                ? baseQuery.OrderByDescending(z => z.ZoneId)
                : baseQuery.OrderBy(z => z.ZoneId)
        };

        var projected = ordered.Select(z => new ZoneListItemDto(
            z.ZoneId,
            z.ZoneName,
            z.Location,
            z.Pincode,
            z.Description,
            z.Status,
            z.CreatedAt,
            z.AdminUserId,
            z.AdminUser != null ? z.AdminUser.FullName : null,
            context.Meters.Count(m => m.ZoneId == z.ZoneId),
            context.Meters.Count(m => m.ZoneId == z.ZoneId && m.Status == "Active"),
            context.Users.Count(u => u.ZoneId == z.ZoneId && context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)))));

        return await projected.ToPagedResultAsync(query, cancellationToken);
    }

    public async Task<ZoneDetailDto?> GetDetailsAsync(int id, CancellationToken cancellationToken = default)
    {
        var user = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (user is { IsZoneAdmin: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedZoneId(user, id);
        }
        else if (user is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == id)
            .Select(z => new ZoneDetailDto(
                z.ZoneId,
                z.ZoneName,
                z.Location,
                z.Pincode,
                z.Description,
                z.Status,
                z.CreatedAt,
                z.AdminUserId,
                z.AdminUser != null ? z.AdminUser.FullName : null,
                z.AdminUser != null ? z.AdminUser.Email : null,
                context.Meters.Count(m => m.ZoneId == z.ZoneId),
                context.Meters.Count(m => m.ZoneId == z.ZoneId && m.Status == "Active"),
                context.Meters.Count(m => m.ZoneId == z.ZoneId && m.Status == "Deactivated"),
                context.Meters.Count(m => m.ZoneId == z.ZoneId && m.Status == "Pending"),
                context.Users.Count(u => u.ZoneId == z.ZoneId && context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)))))
            .FirstOrDefaultAsync(cancellationToken);
    }
}

public sealed class UserReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IUserReadService
{
    public async Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.Users
            .AsNoTracking()
            .OrderBy(u => u.Id)
            .Select(u => new UserDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault() ?? string.Empty,
                u.Status,
                u.ZoneId,
                u.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<UserDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Users.AsNoTracking().Where(u => u.Id == id);

        if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, id);
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(u => u.Id == currentUser.UserId ||
                (u.ZoneId == zoneId &&
                 context.UserRoles.Any(ur =>
                     ur.UserId == u.Id &&
                     context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer))));
        }

        return await query
            .Select(u => new UserDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault() ?? string.Empty,
                u.Status,
                u.ZoneId,
                u.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UserDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Users.AsNoTracking().Where(u => u.ZoneId == zoneId);

        if (currentUser is { IsZoneAdmin: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, zoneId);
            query = query.Where(u => context.UserRoles.Any(ur =>
                ur.UserId == u.Id &&
                context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)));
        }
        else if (currentUser is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await query
            .OrderBy(u => u.Id)
            .Select(u => new UserDto(
                u.Id,
                u.FullName,
                u.Email ?? string.Empty,
                u.PhoneNumber,
                context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault() ?? string.Empty,
                u.Status,
                u.ZoneId,
                u.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<UserListItemDto>>> GetPagedAsync(
        UserPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveZoneId = query.ZoneId;
        var effectiveRole = query.Role;

        if (currentUser is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, query.ZoneId);
            if (!string.IsNullOrWhiteSpace(query.Role) &&
                !string.Equals(query.Role.Trim(), MdmsRoles.Consumer, StringComparison.OrdinalIgnoreCase))
            {
                throw new MDMS.Application.Exceptions.ForbiddenAccessException(
                    "Zone administrators can only query consumer accounts.");
            }
            effectiveRole = MdmsRoles.Consumer;
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<PagedResult<UserListItemDto>>.NotFound("Zone not found");
            }
        }

        var baseQuery = context.Users.AsNoTracking();

        if (effectiveZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(u => u.ZoneId == effectiveZoneId.Value);
        }

        if (!string.IsNullOrWhiteSpace(effectiveRole))
        {
            var role = effectiveRole.Trim();
            baseQuery = baseQuery.Where(u =>
                context.UserRoles.Any(ur =>
                    ur.UserId == u.Id &&
                    context.Roles.Any(r => r.Id == ur.RoleId && r.Name != null && EF.Functions.ILike(r.Name, role))));
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(u => EF.Functions.ILike(u.Status, status));
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(u =>
                EF.Functions.ILike(u.FullName, pattern)
                || (u.Email != null && EF.Functions.ILike(u.Email, pattern))
                || (u.PhoneNumber != null && EF.Functions.ILike(u.PhoneNumber, pattern))
                || (u.Zone != null && EF.Functions.ILike(u.Zone.ZoneName, pattern)));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "fullname" => desc
                ? baseQuery.OrderByDescending(u => u.FullName).ThenBy(u => u.Id)
                : baseQuery.OrderBy(u => u.FullName).ThenBy(u => u.Id),
            "email" => desc
                ? baseQuery.OrderByDescending(u => u.Email).ThenBy(u => u.Id)
                : baseQuery.OrderBy(u => u.Email).ThenBy(u => u.Id),
            "role" => desc
                ? baseQuery.OrderByDescending(u => context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault()).ThenBy(u => u.Id)
                : baseQuery.OrderBy(u => context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault()).ThenBy(u => u.Id),
            "status" => desc
                ? baseQuery.OrderByDescending(u => u.Status).ThenBy(u => u.Id)
                : baseQuery.OrderBy(u => u.Status).ThenBy(u => u.Id),
            "zonename" => desc
                ? baseQuery.OrderByDescending(u => u.Zone != null ? u.Zone.ZoneName : null).ThenBy(u => u.Id)
                : baseQuery.OrderBy(u => u.Zone != null ? u.Zone.ZoneName : null).ThenBy(u => u.Id),
            "metercount" => desc
                ? baseQuery.OrderByDescending(u => u.Meters.Count).ThenBy(u => u.Id)
                : baseQuery.OrderBy(u => u.Meters.Count).ThenBy(u => u.Id),
            "createdat" => desc
                ? baseQuery.OrderByDescending(u => u.CreatedAt).ThenBy(u => u.Id)
                : baseQuery.OrderBy(u => u.CreatedAt).ThenBy(u => u.Id),
            _ => desc
                ? baseQuery.OrderByDescending(u => u.Id)
                : baseQuery.OrderBy(u => u.Id)
        };

        var projected = ordered.Select(u => new UserListItemDto(
            u.Id,
            u.FullName,
            u.Email ?? string.Empty,
            u.PhoneNumber,
            context.UserRoles
                .Where(ur => ur.UserId == u.Id)
                .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                .FirstOrDefault() ?? string.Empty,
            u.Status,
            u.ZoneId,
            u.Zone != null ? u.Zone.ZoneName : null,
            u.Meters.Count,
            u.CreatedAt));

        return ScopedReadResult<PagedResult<UserListItemDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }

    public async Task<UserDetailDto?> GetDetailsAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Users.AsNoTracking().Where(u => u.Id == id);

        if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, id);
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(u => u.Id == currentUser.UserId ||
                (u.ZoneId == zoneId &&
                 context.UserRoles.Any(ur =>
                     ur.UserId == u.Id &&
                     context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer))));
        }

        var user = await query
            .Select(u => new
            {
                UserId = u.Id,
                u.FullName,
                Email = u.Email ?? string.Empty,
                Phone = u.PhoneNumber,
                Role = context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault() ?? string.Empty,
                u.Status,
                u.ZoneId,
                ZoneName = u.Zone != null ? u.Zone.ZoneName : null,
                u.CreatedAt
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null)
        {
            return null;
        }

        var meters = await (
            from m in context.Meters.AsNoTracking()
            join z in context.Zones.AsNoTracking() on m.ZoneId equals z.ZoneId
            where m.OwnerUserId == id
            orderby m.MeterId
            select new MeterListItemDto(
                m.MeterId,
                m.MeterNumber,
                m.OwnerUserId,
                user.FullName,
                m.ZoneId,
                z.ZoneName,
                m.Address,
                m.Status,
                m.InstalledDate,
                m.TariffCategory,
                m.LastReading,
                m.Latitude,
                m.Longitude))
            .ToListAsync(cancellationToken);

        return new UserDetailDto(
            user.UserId,
            user.FullName,
            user.Email,
            user.Phone,
            user.Role,
            user.Status,
            user.ZoneId,
            user.ZoneName,
            user.CreatedAt,
            meters.Count,
            meters.Count(m => string.Equals(m.Status, "Active", StringComparison.OrdinalIgnoreCase)),
            meters);
    }

    public async Task<ScopedReadResult<UserNotificationPreferenceDto>> GetNotificationPreferencesAsync(
        int userId,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, userId);
        }

        var userExists = await context.Users
            .AsNoTracking()
            .AnyAsync(u => u.Id == userId, cancellationToken);
        if (!userExists)
        {
            return ScopedReadResult<UserNotificationPreferenceDto>.NotFound("User not found");
        }

        var preference = await context.UserNotificationPreferences
            .AsNoTracking()
            .Where(p => p.UserId == userId)
            .Select(p => new UserNotificationPreferenceDto(
                p.PreferenceId,
                p.UserId,
                p.User.FullName,
                p.User.Email ?? string.Empty,
                p.EmailNotifications,
                p.Smsnotifications,
                p.UpdatedAt))
            .FirstOrDefaultAsync(cancellationToken);

        return preference is null
            ? ScopedReadResult<UserNotificationPreferenceDto>.NotFound("Notification preferences not found")
            : ScopedReadResult<UserNotificationPreferenceDto>.Ok(preference);
    }
}

public sealed class MeterReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IMeterReadService
{
    public async Task<IReadOnlyList<MeterDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.Meters
            .AsNoTracking()
            .OrderBy(m => m.MeterId)
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading, m.Latitude, m.Longitude))
            .ToListAsync(cancellationToken);
    }

    public async Task<MeterDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Meters.AsNoTracking().Where(m => m.MeterId == id);

        if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(m => m.ZoneId == zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            query = query.Where(m => m.OwnerUserId == currentUser.UserId);
        }

        return await query
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading, m.Latitude, m.Longitude))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MeterDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (currentUser is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, zoneId);
        }

        return await context.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == zoneId)
            .OrderBy(m => m.MeterId)
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading, m.Latitude, m.Longitude))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MeterDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Meters.AsNoTracking().Where(m => m.OwnerUserId == userId);

        if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, userId);
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(m => m.ZoneId == zoneId);
        }

        return await query
            .OrderBy(m => m.MeterId)
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading, m.Latitude, m.Longitude))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<MeterListItemDto>>> GetPagedAsync(
        MeterPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var queryResult = await BuildFilteredQueryAsync(query, cancellationToken);
        if (queryResult.Value is null)
        {
            return ScopedReadResult<PagedResult<MeterListItemDto>>.NotFound(queryResult.NotFoundMessage!);
        }

        return ScopedReadResult<PagedResult<MeterListItemDto>>.Ok(
            await queryResult.Value.ToPagedResultAsync(query, cancellationToken));
    }

    public async Task<ScopedReadResult<IReadOnlyList<MeterListItemDto>>> GetAllFilteredAsync(
        MeterPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var queryResult = await BuildFilteredQueryAsync(query, cancellationToken);
        if (queryResult.Value is null)
        {
            return ScopedReadResult<IReadOnlyList<MeterListItemDto>>.NotFound(queryResult.NotFoundMessage!);
        }

        return ScopedReadResult<IReadOnlyList<MeterListItemDto>>.Ok(
            await queryResult.Value.ToListAsync(cancellationToken));
    }

    private async Task<ScopedReadResult<IQueryable<MeterListItemDto>>> BuildFilteredQueryAsync(
        MeterPagedQuery query,
        CancellationToken cancellationToken)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveZoneId = query.ZoneId;
        var effectiveUserId = query.UserId;

        if (currentUser is { IsZoneAdmin: true })
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, query.ZoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RejectForeignZoneParameter(currentUser, query.ZoneId);
            effectiveUserId = AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, query.UserId);
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<IQueryable<MeterListItemDto>>.NotFound("Zone not found");
            }
        }

        if (effectiveUserId.HasValue)
        {
            var userZone = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == effectiveUserId.Value)
                .Select(u => new { UserId = u.Id, u.ZoneId })
                .FirstOrDefaultAsync(cancellationToken);

            if (userZone is null)
            {
                return ScopedReadResult<IQueryable<MeterListItemDto>>.NotFound("User not found");
            }

            if (effectiveZoneId.HasValue && userZone.ZoneId != effectiveZoneId.Value)
            {
                return ScopedReadResult<IQueryable<MeterListItemDto>>.NotFound("User not found in the specified zone");
            }
        }

        var baseQuery =
            from m in context.Meters.AsNoTracking()
            join u in context.Users.AsNoTracking() on m.OwnerUserId equals u.Id
            join z in context.Zones.AsNoTracking() on m.ZoneId equals z.ZoneId
            select new { m, OwnerName = u.FullName, ZoneName = z.ZoneName };

        if (effectiveZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.m.ZoneId == effectiveZoneId.Value);
        }

        if (effectiveUserId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.m.OwnerUserId == effectiveUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(x => EF.Functions.ILike(x.m.Status, status));
        }

        if (!string.IsNullOrWhiteSpace(query.TariffCategory))
        {
            var tariff = query.TariffCategory.Trim();
            baseQuery = baseQuery.Where(x => x.m.TariffCategory != null && EF.Functions.ILike(x.m.TariffCategory, tariff));
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(x =>
                EF.Functions.ILike(x.m.MeterNumber, pattern)
                || (x.m.Address != null && EF.Functions.ILike(x.m.Address, pattern))
                || EF.Functions.ILike(x.OwnerName, pattern)
                || EF.Functions.ILike(x.ZoneName, pattern));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "meternumber" => desc
                ? baseQuery.OrderByDescending(x => x.m.MeterNumber).ThenBy(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.m.MeterNumber).ThenBy(x => x.m.MeterId),
            "ownername" => desc
                ? baseQuery.OrderByDescending(x => x.OwnerName).ThenBy(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.OwnerName).ThenBy(x => x.m.MeterId),
            "zonename" => desc
                ? baseQuery.OrderByDescending(x => x.ZoneName).ThenBy(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.ZoneName).ThenBy(x => x.m.MeterId),
            "status" => desc
                ? baseQuery.OrderByDescending(x => x.m.Status).ThenBy(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.m.Status).ThenBy(x => x.m.MeterId),
            "tariffcategory" => desc
                ? baseQuery.OrderByDescending(x => x.m.TariffCategory).ThenBy(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.m.TariffCategory).ThenBy(x => x.m.MeterId),
            "lastreading" => desc
                ? baseQuery.OrderByDescending(x => x.m.LastReading).ThenBy(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.m.LastReading).ThenBy(x => x.m.MeterId),
            "installeddate" => desc
                ? baseQuery.OrderByDescending(x => x.m.InstalledDate).ThenBy(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.m.InstalledDate).ThenBy(x => x.m.MeterId),
            _ => desc
                ? baseQuery.OrderByDescending(x => x.m.MeterId)
                : baseQuery.OrderBy(x => x.m.MeterId)
        };

        var projected = ordered.Select(x => new MeterListItemDto(
            x.m.MeterId,
            x.m.MeterNumber,
            x.m.OwnerUserId,
            x.OwnerName,
            x.m.ZoneId,
            x.ZoneName,
            x.m.Address,
            x.m.Status,
            x.m.InstalledDate,
            x.m.TariffCategory,
            x.m.LastReading,
            x.m.Latitude,
            x.m.Longitude));

        return ScopedReadResult<IQueryable<MeterListItemDto>>.Ok(projected);
    }

    public async Task<MeterDetailDto?> GetDetailsAsync(
        int id,
        int? zoneId = null,
        int? userId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (currentUser is { IsZoneAdmin: true })
        {
            zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RejectForeignZoneParameter(currentUser, zoneId);
            userId = AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, userId);
        }

        var query =
            from m in context.Meters.AsNoTracking()
            join u in context.Users.AsNoTracking() on m.OwnerUserId equals u.Id
            join z in context.Zones.AsNoTracking() on m.ZoneId equals z.ZoneId
            where m.MeterId == id
            select new { m, u, z };

        if (zoneId.HasValue)
        {
            query = query.Where(x => x.m.ZoneId == zoneId.Value);
        }

        if (userId.HasValue)
        {
            query = query.Where(x => x.m.OwnerUserId == userId.Value);
        }

        return await query
            .Select(x => new MeterDetailDto(
                x.m.MeterId,
                x.m.MeterNumber,
                x.m.OwnerUserId,
                x.u.FullName,
                x.u.Email ?? string.Empty,
                x.u.PhoneNumber,
                x.m.ZoneId,
                x.z.ZoneName,
                x.m.Address,
                x.m.Status,
                x.m.InstalledDate,
                x.m.TariffCategory,
                x.m.LastReading,
                context.MeterReadings
                    .Where(r => r.MeterId == x.m.MeterId)
                    .OrderByDescending(r => r.ReadingTime)
                    .ThenByDescending(r => r.ReadingId)
                    .Select(r => (DateTime?)r.ReadingTime)
                    .FirstOrDefault(),
                context.MeterReadings
                    .Where(r => r.MeterId == x.m.MeterId)
                    .OrderByDescending(r => r.ReadingTime)
                    .ThenByDescending(r => r.ReadingId)
                    .Select(r => r.Source)
                    .FirstOrDefault(),
                x.m.Latitude,
                x.m.Longitude))
            .FirstOrDefaultAsync(cancellationToken);
    }
}
