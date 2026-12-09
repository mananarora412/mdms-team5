using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Scoped query service for per-channel NotificationDeliveries (S01).
/// EnterpriseAdmin can query across users; ZoneAdmin and Consumer are restricted to their own records.
/// </summary>
public sealed class NotificationDeliveryReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : INotificationDeliveryReadService
{
    public async Task<ScopedReadResult<PagedResult<NotificationDeliveryDto>>> GetPagedAsync(
        NotificationDeliveryPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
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
                return ScopedReadResult<PagedResult<NotificationDeliveryDto>>.NotFound("User not found");
            }
        }

        var baseQuery = context.NotificationDeliveries.AsNoTracking();

        if (effectiveUserId.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.RecipientUserId == effectiveUserId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.NotificationType))
        {
            var type = query.NotificationType.Trim();
            baseQuery = baseQuery.Where(d => EF.Functions.ILike(d.NotificationType, type));
        }

        if (!string.IsNullOrWhiteSpace(query.Channel))
        {
            var channel = query.Channel.Trim();
            baseQuery = baseQuery.Where(d => EF.Functions.ILike(d.Channel, channel));
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(d => EF.Functions.ILike(d.Status, status));
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(d =>
                EF.Functions.ILike(d.EventId, pattern)
                || EF.Functions.ILike(d.NotificationType, pattern)
                || EF.Functions.ILike(d.Channel, pattern)
                || EF.Functions.ILike(d.Status, pattern)
                || (d.ProviderMessageId != null && EF.Functions.ILike(d.ProviderMessageId, pattern)));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir, defaultDesc: true);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "deliveryid" => desc
                ? baseQuery.OrderByDescending(d => d.DeliveryId)
                : baseQuery.OrderBy(d => d.DeliveryId),
            "channel" => desc
                ? baseQuery.OrderByDescending(d => d.Channel).ThenByDescending(d => d.DeliveryId)
                : baseQuery.OrderBy(d => d.Channel).ThenBy(d => d.DeliveryId),
            "status" => desc
                ? baseQuery.OrderByDescending(d => d.Status).ThenByDescending(d => d.DeliveryId)
                : baseQuery.OrderBy(d => d.Status).ThenBy(d => d.DeliveryId),
            "notificationtype" => desc
                ? baseQuery.OrderByDescending(d => d.NotificationType).ThenByDescending(d => d.DeliveryId)
                : baseQuery.OrderBy(d => d.NotificationType).ThenBy(d => d.DeliveryId),
            "attemptcount" => desc
                ? baseQuery.OrderByDescending(d => d.AttemptCount).ThenByDescending(d => d.DeliveryId)
                : baseQuery.OrderBy(d => d.AttemptCount).ThenBy(d => d.DeliveryId),
            _ => desc
                ? baseQuery.OrderByDescending(d => d.CreatedAtUtc).ThenByDescending(d => d.DeliveryId)
                : baseQuery.OrderBy(d => d.CreatedAtUtc).ThenBy(d => d.DeliveryId)
        };

        var projected = ordered.Select(d => new NotificationDeliveryDto(
            d.DeliveryId,
            d.NotificationId,
            d.EventId,
            d.RecipientUserId,
            d.NotificationType,
            d.Channel,
            d.Status,
            d.ProviderMessageId,
            d.AttemptCount,
            d.ProviderAcceptedAtUtc,
            d.ConfirmedDeliveredAtUtc,
            d.ErrorMessage,
            d.CreatedAtUtc));

        return ScopedReadResult<PagedResult<NotificationDeliveryDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }
}
