using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class NotificationOperationsService(
    MdmsDbContext dbContext,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter,
    TimeProvider timeProvider) : INotificationOperationsService
{
    public async Task<IReadOnlyList<NotificationDto>> GetLatestForCurrentUserAsync(
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();
        var clampedLimit = Math.Clamp(limit, 1, 50);

        return await dbContext.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == actor.UserId)
            .OrderByDescending(n => n.CreatedAt)
            .ThenByDescending(n => n.NotificationId)
            .Take(clampedLimit)
            .Select(n => new NotificationDto(
                n.NotificationId,
                n.UserId,
                n.Title,
                n.Message,
                n.Type,
                n.IsRead,
                n.CreatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<UnreadCountDto> GetUnreadCountForCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();
        var count = await dbContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == actor.UserId && !n.IsRead, cancellationToken);
        return new UnreadCountDto(count);
    }

    public async Task<MutationResult<NotificationActionResponse>> MarkAsReadAsync(
        int notificationId,
        CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();

        var notification = await dbContext.Notifications
            .FirstOrDefaultAsync(n => n.NotificationId == notificationId, cancellationToken);

        if (notification is null)
        {
            return MutationResult<NotificationActionResponse>.NotFound("Notification not found.");
        }

        if (notification.UserId != actor.UserId)
        {
            return MutationResult<NotificationActionResponse>.Forbidden(
                "You do not have permission to modify another user's notifications.");
        }

        if (!notification.IsRead)
        {
            notification.IsRead = true;
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var unreadCount = await dbContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == actor.UserId && !n.IsRead, cancellationToken);

        return MutationResult<NotificationActionResponse>.Ok(new NotificationActionResponse(
            new NotificationDto(
                notification.NotificationId,
                notification.UserId,
                notification.Title,
                notification.Message,
                notification.Type,
                notification.IsRead,
                notification.CreatedAt),
            unreadCount));
    }

    public async Task<MutationResult<MarkAllNotificationsReadResponse>> MarkAllAsReadAsync(
        CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();

        var unread = await dbContext.Notifications
            .Where(n => n.UserId == actor.UserId && !n.IsRead)
            .ToListAsync(cancellationToken);

        foreach (var item in unread)
        {
            item.IsRead = true;
        }

        if (unread.Count > 0)
        {
            auditWriter.Add(new AuditEntry(
                actor.UserId,
                "Notification.MarkAllRead",
                $"User:{actor.UserId}",
                "Success",
                $"Marked {unread.Count} notification(s) as read."));
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        var remainingUnread = await dbContext.Notifications
            .AsNoTracking()
            .CountAsync(n => n.UserId == actor.UserId && !n.IsRead, cancellationToken);

        return MutationResult<MarkAllNotificationsReadResponse>.Ok(
            new MarkAllNotificationsReadResponse(unread.Count, remainingUnread));
    }

    public async Task<MutationResult<UserNotificationPreferenceDto>> GetCurrentUserPreferencesAsync(
        CancellationToken cancellationToken = default)
    {
        var actor = currentUserService.GetRequiredUser();
        var pref = await dbContext.UserNotificationPreferences
            .AsNoTracking()
            .Where(p => p.UserId == actor.UserId)
            .Select(p => new UserNotificationPreferenceDto(
                p.PreferenceId,
                p.UserId,
                p.User.FullName,
                p.User.Email ?? string.Empty,
                p.EmailNotifications,
                p.Smsnotifications,
                p.UpdatedAt))
            .FirstOrDefaultAsync(cancellationToken);

        if (pref is null)
        {
            var userInfo = await dbContext.Users
                .AsNoTracking()
                .Where(u => u.Id == actor.UserId)
                .Select(u => new { u.FullName, Email = u.Email ?? string.Empty })
                .FirstOrDefaultAsync(cancellationToken);
            if (userInfo is null)
            {
                return MutationResult<UserNotificationPreferenceDto>.NotFound("User not found.");
            }

            pref = new UserNotificationPreferenceDto(0, actor.UserId, userInfo.FullName, userInfo.Email, true, false, null);
        }

        return MutationResult<UserNotificationPreferenceDto>.Ok(pref);
    }

    public async Task<MutationResult<UserNotificationPreferenceDto>> UpdatePreferencesAsync(
        int userId,
        UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = currentUserService.GetRequiredUser();

        if (!actor.IsEnterpriseAdmin && actor.UserId != userId)
        {
            return MutationResult<UserNotificationPreferenceDto>.Forbidden(
                "You do not have permission to update another user's notification preferences.");
        }

        var userInfo = await dbContext.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new { u.FullName, Email = u.Email ?? string.Empty })
            .FirstOrDefaultAsync(cancellationToken);
        if (userInfo is null)
        {
            return MutationResult<UserNotificationPreferenceDto>.NotFound("User not found.");
        }

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var pref = await dbContext.UserNotificationPreferences
            .FirstOrDefaultAsync(p => p.UserId == userId, cancellationToken);

        if (pref is null)
        {
            pref = new UserNotificationPreference
            {
                UserId = userId,
                EmailNotifications = request.EmailNotifications,
                Smsnotifications = request.SmsNotifications,
                UpdatedAt = nowUtc
            };
            dbContext.UserNotificationPreferences.Add(pref);
        }
        else
        {
            pref.EmailNotifications = request.EmailNotifications;
            pref.Smsnotifications = request.SmsNotifications;
            pref.UpdatedAt = nowUtc;
        }

        auditWriter.Add(new AuditEntry(
            actor.UserId,
            "NotificationPreference.Update",
            $"User:{userId}",
            "Success",
            $"Updated notification preferences (Email={request.EmailNotifications}, SMS={request.SmsNotifications})."));

        await dbContext.SaveChangesAsync(cancellationToken);

        return MutationResult<UserNotificationPreferenceDto>.Ok(new UserNotificationPreferenceDto(
            pref.PreferenceId,
            pref.UserId,
            userInfo.FullName,
            userInfo.Email,
            pref.EmailNotifications,
            pref.Smsnotifications,
            pref.UpdatedAt));
    }
}
