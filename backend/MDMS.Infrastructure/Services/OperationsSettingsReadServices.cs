using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class AlertReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IAlertReadService
{
    public async Task<IReadOnlyList<AlertDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.Alerts
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.AlertId)
            .Select(a => new AlertDto(
                a.AlertId, a.ZoneId, a.MeterId, a.Title, a.Description, a.Severity, a.Status, a.CreatedAt,
                a.RuleType, a.ObservedValue, a.ThresholdValue, a.EvaluationWindowStartUtc, a.EvaluationWindowEndUtc,
                a.AcknowledgedByUserId, a.AcknowledgedAtUtc, a.ResolvedByUserId, a.ResolvedAtUtc, a.ResolutionNote,
                a.Meter != null ? a.Meter.MeterNumber : null,
                a.Meter != null ? a.Meter.OwnerUserId : null,
                a.Meter != null ? a.Meter.User.FullName : null))
            .ToListAsync(cancellationToken);
    }

    public async Task<AlertDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Alerts.AsNoTracking().Where(a => a.AlertId == id);

        if (currentUser is { IsConsumer: true })
        {
            query = query.Where(a => a.Meter != null && a.Meter.OwnerUserId == currentUser.UserId);
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(a => a.ZoneId == zoneId);
        }

        return await query
            .Select(a => new AlertDto(
                a.AlertId, a.ZoneId, a.MeterId, a.Title, a.Description, a.Severity, a.Status, a.CreatedAt,
                a.RuleType, a.ObservedValue, a.ThresholdValue, a.EvaluationWindowStartUtc, a.EvaluationWindowEndUtc,
                a.AcknowledgedByUserId, a.AcknowledgedAtUtc, a.ResolvedByUserId, a.ResolvedAtUtc, a.ResolutionNote,
                a.Meter != null ? a.Meter.MeterNumber : null,
                a.Meter != null ? a.Meter.OwnerUserId : null,
                a.Meter != null ? a.Meter.User.FullName : null))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AlertDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default)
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

        return await context.Alerts
            .AsNoTracking()
            .Where(a => a.ZoneId == zoneId)
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.AlertId)
            .Select(a => new AlertDto(
                a.AlertId, a.ZoneId, a.MeterId, a.Title, a.Description, a.Severity, a.Status, a.CreatedAt,
                a.RuleType, a.ObservedValue, a.ThresholdValue, a.EvaluationWindowStartUtc, a.EvaluationWindowEndUtc,
                a.AcknowledgedByUserId, a.AcknowledgedAtUtc, a.ResolvedByUserId, a.ResolvedAtUtc, a.ResolutionNote,
                a.Meter != null ? a.Meter.MeterNumber : null,
                a.Meter != null ? a.Meter.OwnerUserId : null,
                a.Meter != null ? a.Meter.User.FullName : null))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<AlertListItemDto>>> GetPagedAsync(
        AlertPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveZoneId = query.ZoneId;

        if (currentUser is { IsConsumer: true })
        {
            if (query.ZoneId.HasValue && currentUser.ZoneId != query.ZoneId.Value)
            {
                return ScopedReadResult<PagedResult<AlertListItemDto>>.NotFound("Zone not found");
            }

            effectiveZoneId = currentUser.ZoneId;
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, query.ZoneId);
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<PagedResult<AlertListItemDto>>.NotFound("Zone not found");
            }
        }

        if (query.MeterId.HasValue)
        {
            var meter = await context.Meters
                .AsNoTracking()
                .Where(m => m.MeterId == query.MeterId.Value)
                .Select(m => new { m.MeterId, m.ZoneId, m.OwnerUserId })
                .FirstOrDefaultAsync(cancellationToken);

            if (meter is null)
            {
                return ScopedReadResult<PagedResult<AlertListItemDto>>.NotFound("Meter not found");
            }

            if (effectiveZoneId.HasValue && meter.ZoneId != effectiveZoneId.Value)
            {
                return ScopedReadResult<PagedResult<AlertListItemDto>>.NotFound("Meter not found in the specified zone");
            }

            if (currentUser.IsConsumer && meter.OwnerUserId != currentUser.UserId)
            {
                return ScopedReadResult<PagedResult<AlertListItemDto>>.NotFound("Meter not found");
            }
        }

        var baseQuery = context.Alerts.AsNoTracking();

        if (effectiveZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(a => a.ZoneId == effectiveZoneId.Value);
        }

        if (currentUser.IsConsumer)
        {
            baseQuery = baseQuery.Where(a => a.Meter != null && a.Meter.OwnerUserId == currentUser.UserId);
        }

        if (query.MeterId.HasValue)
        {
            baseQuery = baseQuery.Where(a => a.MeterId == query.MeterId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Severity))
        {
            var severity = query.Severity.Trim();
            baseQuery = baseQuery.Where(a => EF.Functions.ILike(a.Severity, severity));
        }

        if (!string.IsNullOrWhiteSpace(query.RuleType))
        {
            var ruleType = query.RuleType.Trim();
            baseQuery = baseQuery.Where(a => EF.Functions.ILike(a.RuleType, ruleType));
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(a => EF.Functions.ILike(a.Status, status));
        }

        if (query.From.HasValue)
        {
            var fromUtc = ReportingTimeHelper.IstDayStartUtc(query.From.Value);
            baseQuery = baseQuery.Where(a => a.CreatedAt >= fromUtc);
        }

        if (query.To.HasValue)
        {
            var toExclusiveUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(query.To.Value);
            baseQuery = baseQuery.Where(a => a.CreatedAt < toExclusiveUtc);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(a =>
                EF.Functions.ILike(a.Title, pattern)
                || (a.Description != null && EF.Functions.ILike(a.Description, pattern))
                || EF.Functions.ILike(a.Zone.ZoneName, pattern)
                || (a.Meter != null && EF.Functions.ILike(a.Meter.MeterNumber, pattern)));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir, defaultDesc: true);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "alertid" => desc
                ? baseQuery.OrderByDescending(a => a.AlertId)
                : baseQuery.OrderBy(a => a.AlertId),
            "severity" => desc
                ? baseQuery.OrderByDescending(a => a.Severity).ThenByDescending(a => a.AlertId)
                : baseQuery.OrderBy(a => a.Severity).ThenBy(a => a.AlertId),
            "status" => desc
                ? baseQuery.OrderByDescending(a => a.Status).ThenByDescending(a => a.AlertId)
                : baseQuery.OrderBy(a => a.Status).ThenBy(a => a.AlertId),
            "title" => desc
                ? baseQuery.OrderByDescending(a => a.Title).ThenByDescending(a => a.AlertId)
                : baseQuery.OrderBy(a => a.Title).ThenBy(a => a.AlertId),
            "zonename" => desc
                ? baseQuery.OrderByDescending(a => a.Zone.ZoneName).ThenByDescending(a => a.AlertId)
                : baseQuery.OrderBy(a => a.Zone.ZoneName).ThenBy(a => a.AlertId),
            _ => desc
                ? baseQuery.OrderByDescending(a => a.CreatedAt).ThenByDescending(a => a.AlertId)
                : baseQuery.OrderBy(a => a.CreatedAt).ThenBy(a => a.AlertId)
        };

        var projected = ordered.Select(a => new AlertListItemDto(
            a.AlertId,
            a.ZoneId,
            a.Zone.ZoneName,
            a.MeterId,
            a.Meter != null ? a.Meter.MeterNumber : null,
            a.Title,
            a.Description,
            a.Severity,
            a.Status,
            a.CreatedAt,
            a.RuleType,
            a.ObservedValue,
            a.ThresholdValue,
            a.EvaluationWindowStartUtc,
            a.EvaluationWindowEndUtc,
            a.AcknowledgedAtUtc,
            a.ResolvedAtUtc,
            a.ResolutionNote,
            a.Meter != null ? a.Meter.OwnerUserId : null,
            a.Meter != null ? a.Meter.User.FullName : null));

        return ScopedReadResult<PagedResult<AlertListItemDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }

}

public sealed class NotificationReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : INotificationReadService
{
    public async Task<IReadOnlyList<NotificationDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.Notifications
            .AsNoTracking()
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId)
            .Select(n => new NotificationDto(n.NotificationId, n.UserId, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<NotificationDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Notifications.AsNoTracking().Where(n => n.NotificationId == id);

        if (!currentUser.IsEnterpriseAdmin)
        {
            query = query.Where(n => n.UserId == currentUser.UserId);
        }

        return await query
            .Select(n => new NotificationDto(n.NotificationId, n.UserId, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<NotificationDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, userId);
        }

        return await context.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId)
            .Select(n => new NotificationDto(n.NotificationId, n.UserId, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<NotificationListItemDto>>> GetPagedAsync(
        NotificationPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveUserId = query.UserId;

        if (!currentUser.IsEnterpriseAdmin)
        {
            effectiveUserId = AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, query.UserId);
        }

        if (effectiveUserId.HasValue)
        {
            var userExists = await context.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == effectiveUserId.Value, cancellationToken);
            if (!userExists)
            {
                return ScopedReadResult<PagedResult<NotificationListItemDto>>.NotFound("User not found");
            }
        }

        var baseQuery = context.Notifications.AsNoTracking();

        if (effectiveUserId.HasValue)
        {
            baseQuery = baseQuery.Where(n => n.UserId == effectiveUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Type))
        {
            var type = query.Type.Trim();
            baseQuery = baseQuery.Where(n => n.Type != null && EF.Functions.ILike(n.Type, type));
        }

        if (query.IsRead.HasValue)
        {
            baseQuery = baseQuery.Where(n => n.IsRead == query.IsRead.Value);
        }

        if (query.From.HasValue)
        {
            var fromUtc = ReportingTimeHelper.IstDayStartUtc(query.From.Value);
            baseQuery = baseQuery.Where(n => n.CreatedAt >= fromUtc);
        }

        if (query.To.HasValue)
        {
            var toExclusiveUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(query.To.Value);
            baseQuery = baseQuery.Where(n => n.CreatedAt < toExclusiveUtc);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(n =>
                EF.Functions.ILike(n.Title, pattern)
                || (n.Message != null && EF.Functions.ILike(n.Message, pattern))
                || (n.Type != null && EF.Functions.ILike(n.Type, pattern))
                || EF.Functions.ILike(n.User.FullName, pattern));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir, defaultDesc: true);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "notificationid" => desc
                ? baseQuery.OrderByDescending(n => n.NotificationId)
                : baseQuery.OrderBy(n => n.NotificationId),
            "title" => desc
                ? baseQuery.OrderByDescending(n => n.Title).ThenByDescending(n => n.NotificationId)
                : baseQuery.OrderBy(n => n.Title).ThenBy(n => n.NotificationId),
            "type" => desc
                ? baseQuery.OrderByDescending(n => n.Type).ThenByDescending(n => n.NotificationId)
                : baseQuery.OrderBy(n => n.Type).ThenBy(n => n.NotificationId),
            "isread" => desc
                ? baseQuery.OrderByDescending(n => n.IsRead).ThenByDescending(n => n.NotificationId)
                : baseQuery.OrderBy(n => n.IsRead).ThenBy(n => n.NotificationId),
            _ => desc
                ? baseQuery.OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.NotificationId)
                : baseQuery.OrderBy(n => n.CreatedAt).ThenBy(n => n.NotificationId)
        };

        var projected = ordered.Select(n => new NotificationListItemDto(
            n.NotificationId,
            n.UserId,
            n.User.FullName,
            n.Title,
            n.Message,
            n.Type,
            n.IsRead,
            n.CreatedAt));

        return ScopedReadResult<PagedResult<NotificationListItemDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }
}

public sealed class AuditLogReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IAuditLogReadService
{
    private void EnsureEnterpriseAdmin()
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        EnsureEnterpriseAdmin();
        return await context.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.Timestamp)
            .ThenByDescending(a => a.LogId)
            .Select(a => new AuditLogDto(a.LogId, a.UserId, a.Action, a.Resource, a.Status, a.Timestamp))
            .ToListAsync(cancellationToken);
    }

    public async Task<AuditLogDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        EnsureEnterpriseAdmin();
        return await context.AuditLogs
            .AsNoTracking()
            .Where(a => a.LogId == id)
            .Select(a => new AuditLogDto(a.LogId, a.UserId, a.Action, a.Resource, a.Status, a.Timestamp))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<AuditLogDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        EnsureEnterpriseAdmin();
        return await context.AuditLogs
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.Timestamp)
            .ThenByDescending(a => a.LogId)
            .Select(a => new AuditLogDto(a.LogId, a.UserId, a.Action, a.Resource, a.Status, a.Timestamp))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<AuditLogListItemDto>>> GetPagedAsync(
        AuditLogPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var filtered = await BuildFilteredAuditQueryAsync(query, cancellationToken);
        if (filtered.Value is null)
        {
            return ScopedReadResult<PagedResult<AuditLogListItemDto>>.NotFound(filtered.NotFoundMessage!);
        }

        return ScopedReadResult<PagedResult<AuditLogListItemDto>>.Ok(
            await filtered.Value.ToPagedResultAsync(query, cancellationToken));
    }

    public async Task<ScopedReadResult<IReadOnlyList<AuditLogListItemDto>>> GetAllFilteredAsync(
        AuditLogPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var filtered = await BuildFilteredAuditQueryAsync(query, cancellationToken);
        if (filtered.Value is null)
        {
            return ScopedReadResult<IReadOnlyList<AuditLogListItemDto>>.NotFound(filtered.NotFoundMessage!);
        }

        return ScopedReadResult<IReadOnlyList<AuditLogListItemDto>>.Ok(
            await filtered.Value.ToListAsync(cancellationToken));
    }

    private async Task<ScopedReadResult<IQueryable<AuditLogListItemDto>>> BuildFilteredAuditQueryAsync(
        AuditLogPagedQuery query,
        CancellationToken cancellationToken)
    {
        EnsureEnterpriseAdmin();
        if (query.UserId.HasValue)
        {
            var userExists = await context.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == query.UserId.Value, cancellationToken);
            if (!userExists)
            {
                return ScopedReadResult<IQueryable<AuditLogListItemDto>>.NotFound("User not found");
            }
        }

        var baseQuery = context.AuditLogs.AsNoTracking();

        if (query.UserId.HasValue)
        {
            baseQuery = baseQuery.Where(a => a.UserId == query.UserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(a => a.Status != null && EF.Functions.ILike(a.Status, status));
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            baseQuery = baseQuery.Where(a => EF.Functions.ILike(a.Action, action));
        }

        if (!string.IsNullOrWhiteSpace(query.Resource))
        {
            var resourcePattern = SearchPatternHelper.ToContainsPattern(query.Resource.Trim());
            baseQuery = baseQuery.Where(a => a.Resource != null && EF.Functions.ILike(a.Resource, resourcePattern));
        }

        if (query.From.HasValue)
        {
            var fromUtc = ReportingTimeHelper.IstDayStartUtc(query.From.Value);
            baseQuery = baseQuery.Where(a => a.Timestamp >= fromUtc);
        }

        if (query.To.HasValue)
        {
            var toExclusiveUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(query.To.Value);
            baseQuery = baseQuery.Where(a => a.Timestamp < toExclusiveUtc);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(a =>
                EF.Functions.ILike(a.Action, pattern)
                || (a.Resource != null && EF.Functions.ILike(a.Resource, pattern))
                || (a.Status != null && EF.Functions.ILike(a.Status, pattern))
                || (a.User != null && EF.Functions.ILike(a.User.FullName, pattern))
                || (a.User != null && a.User.Email != null && EF.Functions.ILike(a.User.Email, pattern)));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir, defaultDesc: true);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "logid" => desc
                ? baseQuery.OrderByDescending(a => a.LogId)
                : baseQuery.OrderBy(a => a.LogId),
            "action" => desc
                ? baseQuery.OrderByDescending(a => a.Action).ThenByDescending(a => a.LogId)
                : baseQuery.OrderBy(a => a.Action).ThenBy(a => a.LogId),
            "resource" => desc
                ? baseQuery.OrderByDescending(a => a.Resource).ThenByDescending(a => a.LogId)
                : baseQuery.OrderBy(a => a.Resource).ThenBy(a => a.LogId),
            "status" => desc
                ? baseQuery.OrderByDescending(a => a.Status).ThenByDescending(a => a.LogId)
                : baseQuery.OrderBy(a => a.Status).ThenBy(a => a.LogId),
            "username" => desc
                ? baseQuery.OrderByDescending(a => a.User != null ? a.User.FullName : null).ThenByDescending(a => a.LogId)
                : baseQuery.OrderBy(a => a.User != null ? a.User.FullName : null).ThenBy(a => a.LogId),
            _ => desc
                ? baseQuery.OrderByDescending(a => a.Timestamp).ThenByDescending(a => a.LogId)
                : baseQuery.OrderBy(a => a.Timestamp).ThenBy(a => a.LogId)
        };

        var projected = ordered.Select(a => new AuditLogListItemDto(
            a.LogId,
            a.UserId,
            a.User != null ? a.User.FullName : null,
            a.User != null ? a.User.Email : null,
            a.User != null
                ? context.UserRoles
                    .Where(ur => ur.UserId == a.User.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault()
                : null,
            a.Action,
            a.Resource,
            a.Status,
            a.Timestamp));

        return ScopedReadResult<IQueryable<AuditLogListItemDto>>.Ok(projected);
    }
}

public sealed class ZoneSettingReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IZoneSettingReadService
{
    public async Task<IReadOnlyList<ZoneSettingDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.ZoneSettings
            .AsNoTracking()
            .OrderBy(s => s.SettingId)
            .Select(s => new ZoneSettingDto(s.SettingId, s.ZoneId, s.HighConsumptionThreshold, s.LowConsumptionThreshold, s.AbnormalReadingFrequency, s.InactiveMeterDuration, s.EmailNotifications, s.Smsnotifications))
            .ToListAsync(cancellationToken);
    }

    public async Task<ZoneSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.ZoneSettings.AsNoTracking().Where(s => s.SettingId == id);

        if (currentUser is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(s => s.ZoneId == zoneId);
        }

        return await query
            .Select(s => new ZoneSettingDto(s.SettingId, s.ZoneId, s.HighConsumptionThreshold, s.LowConsumptionThreshold, s.AbnormalReadingFrequency, s.InactiveMeterDuration, s.EmailNotifications, s.Smsnotifications))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ZoneSettingDto?> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default)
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

        return await context.ZoneSettings
            .AsNoTracking()
            .Where(s => s.ZoneId == zoneId)
            .Select(s => new ZoneSettingDto(s.SettingId, s.ZoneId, s.HighConsumptionThreshold, s.LowConsumptionThreshold, s.AbnormalReadingFrequency, s.InactiveMeterDuration, s.EmailNotifications, s.Smsnotifications))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ZoneSettingDetailDto>> GetAllDetailsAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.ZoneSettings
            .AsNoTracking()
            .OrderBy(s => s.ZoneId)
            .Select(s => new ZoneSettingDetailDto(
                s.SettingId,
                s.ZoneId,
                s.Zone.ZoneName,
                s.Zone.Status,
                s.HighConsumptionThreshold,
                s.LowConsumptionThreshold,
                s.AbnormalReadingFrequency,
                s.InactiveMeterDuration,
                s.EmailNotifications,
                s.Smsnotifications))
            .ToListAsync(cancellationToken);
    }

    public async Task<ZoneSettingDetailDto?> GetDetailsByZoneAsync(int zoneId, CancellationToken cancellationToken = default)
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

        return await context.ZoneSettings
            .AsNoTracking()
            .Where(s => s.ZoneId == zoneId)
            .Select(s => new ZoneSettingDetailDto(
                s.SettingId,
                s.ZoneId,
                s.Zone.ZoneName,
                s.Zone.Status,
                s.HighConsumptionThreshold,
                s.LowConsumptionThreshold,
                s.AbnormalReadingFrequency,
                s.InactiveMeterDuration,
                s.EmailNotifications,
                s.Smsnotifications))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<ZoneSettingDto>>> GetPagedAsync(
        ZoneSettingPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveZoneId = query.ZoneId;

        if (currentUser is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, query.ZoneId);
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<PagedResult<ZoneSettingDto>>.NotFound("Zone not found");
            }
        }

        var baseQuery = context.ZoneSettings.AsNoTracking();

        if (effectiveZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(s => s.ZoneId == effectiveZoneId.Value);
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "settingid" => desc
                ? baseQuery.OrderByDescending(s => s.SettingId)
                : baseQuery.OrderBy(s => s.SettingId),
            "highconsumptionthreshold" => desc
                ? baseQuery.OrderByDescending(s => s.HighConsumptionThreshold).ThenBy(s => s.SettingId)
                : baseQuery.OrderBy(s => s.HighConsumptionThreshold).ThenBy(s => s.SettingId),
            _ => desc
                ? baseQuery.OrderByDescending(s => s.ZoneId).ThenBy(s => s.SettingId)
                : baseQuery.OrderBy(s => s.ZoneId).ThenBy(s => s.SettingId)
        };

        var projected = ordered.Select(s => new ZoneSettingDto(
            s.SettingId,
            s.ZoneId,
            s.HighConsumptionThreshold,
            s.LowConsumptionThreshold,
            s.AbnormalReadingFrequency,
            s.InactiveMeterDuration,
            s.EmailNotifications,
            s.Smsnotifications));

        return ScopedReadResult<PagedResult<ZoneSettingDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }
}

public sealed class EnterpriseSettingReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IEnterpriseSettingReadService
{
    private void EnsureEnterpriseAdmin()
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
    }

    public async Task<IReadOnlyList<EnterpriseSettingDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        EnsureEnterpriseAdmin();
        return await context.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(s => s.SettingId)
            .Select(s => new EnterpriseSettingDto(
                s.SettingId,
                s.DataRetentionPeriod,
                s.AutoLogoutTimer,
                s.AuditLogRetention,
                s.TimeZone,
                s.DefaultLanguage,
                s.Currency,
                s.EmailNotifications,
                s.Smsnotifications,
                s.TariffMode,
                s.FixedTariffRate,
                s.DateFormat,
                s.LastRetentionRunAtUtc,
                s.LastRetentionSummary))
            .ToListAsync(cancellationToken);
    }

    public async Task<EnterpriseSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        EnsureEnterpriseAdmin();
        return await context.EnterpriseSettings
            .AsNoTracking()
            .Where(s => s.SettingId == id)
            .Select(s => new EnterpriseSettingDto(
                s.SettingId,
                s.DataRetentionPeriod,
                s.AutoLogoutTimer,
                s.AuditLogRetention,
                s.TimeZone,
                s.DefaultLanguage,
                s.Currency,
                s.EmailNotifications,
                s.Smsnotifications,
                s.TariffMode,
                s.FixedTariffRate,
                s.DateFormat,
                s.LastRetentionRunAtUtc,
                s.LastRetentionSummary))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<PagedResult<EnterpriseSettingDto>> GetPagedAsync(
        EnterpriseSettingPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        EnsureEnterpriseAdmin();
        var baseQuery = context.EnterpriseSettings.AsNoTracking();

        var desc = SearchPatternHelper.IsDescending(query.SortDir);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "currency" => desc
                ? baseQuery.OrderByDescending(s => s.Currency).ThenBy(s => s.SettingId)
                : baseQuery.OrderBy(s => s.Currency).ThenBy(s => s.SettingId),
            "timezone" => desc
                ? baseQuery.OrderByDescending(s => s.TimeZone).ThenBy(s => s.SettingId)
                : baseQuery.OrderBy(s => s.TimeZone).ThenBy(s => s.SettingId),
            _ => desc
                ? baseQuery.OrderByDescending(s => s.SettingId)
                : baseQuery.OrderBy(s => s.SettingId)
        };

        var projected = ordered.Select(s => new EnterpriseSettingDto(
            s.SettingId,
            s.DataRetentionPeriod,
            s.AutoLogoutTimer,
            s.AuditLogRetention,
            s.TimeZone,
            s.DefaultLanguage,
            s.Currency,
            s.EmailNotifications,
            s.Smsnotifications,
            s.TariffMode,
            s.FixedTariffRate,
            s.DateFormat,
            s.LastRetentionRunAtUtc,
            s.LastRetentionSummary));

        return await projected.ToPagedResultAsync(query, cancellationToken);
    }
}
