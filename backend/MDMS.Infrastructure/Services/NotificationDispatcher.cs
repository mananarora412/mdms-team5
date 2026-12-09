using System.Text.Json;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Dispatches preference-aware InApp, Email, and SMS notifications for persisted BusinessEvents
/// with per-channel idempotency and bounded retries (S01).
/// </summary>
public sealed class NotificationDispatcher(
    MdmsDbContext dbContext,
    INotificationEmailSender notificationEmailSender,
    ISmsSender smsSender,
    IOptions<NotificationDeliveryOptions> deliveryOptionsAccessor,
    TimeProvider timeProvider,
    ILogger<NotificationDispatcher> logger,
    IRealtimeNotifier? realtimeNotifier = null) : INotificationDispatcher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private sealed record ScopedRecipient(
        User User,
        int? ScopeZoneId,
        bool IsZoneAdminAlertCopy);

    public async Task DispatchEventAsync(
        string eventId,
        string eventType,
        string payloadJson,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(eventId))
        {
            throw new ArgumentException("EventId is required.", nameof(eventId));
        }

        if (string.IsNullOrWhiteSpace(eventType))
        {
            throw new ArgumentException("EventType is required.", nameof(eventType));
        }

        if (string.Equals(eventType.Trim(), "AlertLifecycleChanged", StringComparison.OrdinalIgnoreCase))
        {
            // Alert lifecycle transitions are audited directly by AlertWriteService; no notification fan-out required.
            return;
        }

        var normalizedEventId = eventId.Trim();
        var normalizedEventType = eventType.Trim();
        var recipients = await ResolveScopedRecipientsAsync(normalizedEventType, payloadJson, cancellationToken);
        if (recipients.Count == 0)
        {
            logger.LogDebug(
                "No eligible active recipients resolved for event {EventId} ({EventType}, CorrelationId={CorrelationId}).",
                normalizedEventId,
                normalizedEventType,
                correlationId);
            return;
        }

        var enterpriseSetting = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(s => s.SettingId)
            .FirstOrDefaultAsync(cancellationToken);

        var zoneIds = recipients
            .Where(r => r.ScopeZoneId.HasValue)
            .Select(r => r.ScopeZoneId!.Value)
            .Distinct()
            .ToArray();

        var zoneSettingsByZoneId = zoneIds.Length > 0
            ? await dbContext.ZoneSettings
                .AsNoTracking()
                .Where(z => zoneIds.Contains(z.ZoneId))
                .ToDictionaryAsync(z => z.ZoneId, cancellationToken)
            : new Dictionary<int, ZoneSetting>();

        var userIds = recipients.Select(r => r.User.Id).Distinct().ToArray();
        var prefsByUserId = await dbContext.UserNotificationPreferences
            .AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, cancellationToken);

        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;

        foreach (var recipient in recipients)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!NotificationTemplateBuilder.TryBuild(
                    normalizedEventType,
                    payloadJson,
                    recipient.User.FullName,
                    recipient.IsZoneAdminAlertCopy,
                    out var content))
            {
                throw new InvalidOperationException($"Unsupported or invalid payload for BusinessEvent '{normalizedEventType}'.");
            }

            var (notification, createdInApp) = await EnsureInAppNotificationAsync(
                normalizedEventId,
                recipient.User.Id,
                content,
                nowUtc,
                cancellationToken);

            var inAppDelivery = await EnsureDeliveryRowAsync(
                normalizedEventId,
                recipient.User.Id,
                notification.NotificationId,
                content.NotificationType,
                channel: "InApp",
                initialStatus: createdInApp ? "ConfirmedDelivered" : "ConfirmedDelivered",
                nowUtc,
                cancellationToken);

            if (createdInApp && inAppDelivery.ConfirmedDeliveredAtUtc is null)
            {
                inAppDelivery.Status = "ConfirmedDelivered";
                inAppDelivery.AttemptCount = Math.Max(1, inAppDelivery.AttemptCount);
                inAppDelivery.LastAttemptAtUtc ??= nowUtc;
                inAppDelivery.ConfirmedDeliveredAtUtc = nowUtc;
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            if (createdInApp)
            {
                await PublishRealtimeNotificationBestEffortAsync(
                    recipient.User.Id,
                    notification.NotificationId,
                    correlationId,
                    nowUtc,
                    cancellationToken);
            }

            ZoneSetting? zoneSetting = null;
            if (recipient.ScopeZoneId.HasValue)
            {
                zoneSettingsByZoneId.TryGetValue(recipient.ScopeZoneId.Value, out zoneSetting);
            }

            prefsByUserId.TryGetValue(recipient.User.Id, out var userPref);
            var effectivePrefs = NotificationPreferenceResolver.Resolve(enterpriseSetting, zoneSetting, userPref);

            var emailDelivery = await EnsureDeliveryRowAsync(
                normalizedEventId,
                recipient.User.Id,
                notification.NotificationId,
                content.NotificationType,
                channel: "Email",
                initialStatus: "Pending",
                nowUtc,
                cancellationToken);

            await ProcessChannelDeliveryIfEligibleAsync(
                emailDelivery,
                recipient.User,
                content,
                effectivePrefs,
                allowRetryDueNow: true,
                nowUtc,
                cancellationToken);

            var smsDelivery = await EnsureDeliveryRowAsync(
                normalizedEventId,
                recipient.User.Id,
                notification.NotificationId,
                content.NotificationType,
                channel: "Sms",
                initialStatus: "Pending",
                nowUtc,
                cancellationToken);

            await ProcessChannelDeliveryIfEligibleAsync(
                smsDelivery,
                recipient.User,
                content,
                effectivePrefs,
                allowRetryDueNow: true,
                nowUtc,
                cancellationToken);
        }
    }

    public async Task<int> RetryPendingDeliveriesAsync(CancellationToken cancellationToken = default)
    {
        var options = deliveryOptionsAccessor.Value;
        var nowUtc = timeProvider.GetUtcNow().UtcDateTime;
        var staleClaimCutoff = nowUtc.AddSeconds(-Math.Max(60, options.OperationTimeoutSeconds * 2));
        var claimedIds = await ClaimPendingDeliveryIdsAsync(
            options.BatchSize,
            options.MaxAttempts,
            nowUtc,
            staleClaimCutoff,
            cancellationToken);

        if (claimedIds.Count == 0)
        {
            return 0;
        }

        var deliveries = await dbContext.NotificationDeliveries
            .Include(d => d.RecipientUser)
            .Include(d => d.Notification)
            .Where(d => claimedIds.Contains(d.DeliveryId))
            .OrderBy(d => d.DeliveryId)
            .ToListAsync(cancellationToken);

        var eventIds = deliveries.Select(d => d.EventId).Distinct().ToArray();
        var eventsById = await dbContext.BusinessEvents
            .AsNoTracking()
            .Where(e => eventIds.Contains(e.EventId))
            .ToDictionaryAsync(e => e.EventId, cancellationToken);

        var enterpriseSetting = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(s => s.SettingId)
            .FirstOrDefaultAsync(cancellationToken);

        var recipientZoneIds = deliveries
            .Where(d => d.RecipientUser.ZoneId.HasValue)
            .Select(d => d.RecipientUser.ZoneId!.Value)
            .Distinct()
            .ToArray();

        var zoneSettingsByZoneId = recipientZoneIds.Length > 0
            ? await dbContext.ZoneSettings
                .AsNoTracking()
                .Where(z => recipientZoneIds.Contains(z.ZoneId))
                .ToDictionaryAsync(z => z.ZoneId, cancellationToken)
            : new Dictionary<int, ZoneSetting>();

        var userIds = deliveries.Select(d => d.RecipientUserId).Distinct().ToArray();
        var prefsByUserId = await dbContext.UserNotificationPreferences
            .AsNoTracking()
            .Where(p => userIds.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, cancellationToken);

        var processedCount = 0;

        foreach (var delivery in deliveries)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!string.Equals(delivery.RecipientUser.Status, "Active", StringComparison.OrdinalIgnoreCase))
            {
                delivery.Status = "TerminalFailed";
                delivery.ClaimedAtUtc = null;
                delivery.NextAttemptAtUtc = null;
                delivery.ErrorMessage = "Recipient account is no longer active.";
                await dbContext.SaveChangesAsync(cancellationToken);
                processedCount++;
                continue;
            }

            if (!eventsById.TryGetValue(delivery.EventId, out var businessEvent))
            {
                delivery.Status = "TerminalFailed";
                delivery.ClaimedAtUtc = null;
                delivery.NextAttemptAtUtc = null;
                delivery.ErrorMessage = "Originating business event payload could not be located for retry.";
                await dbContext.SaveChangesAsync(cancellationToken);
                processedCount++;
                continue;
            }

            var isZoneAdminCopy = await IsZoneAdminRecipientAsync(delivery.RecipientUserId, cancellationToken);
            if (!NotificationTemplateBuilder.TryBuild(
                    businessEvent.EventType,
                    businessEvent.PayloadJson,
                    delivery.RecipientUser.FullName,
                    isZoneAdminCopy,
                    out var content))
            {
                delivery.Status = "TerminalFailed";
                delivery.ClaimedAtUtc = null;
                delivery.NextAttemptAtUtc = null;
                delivery.ErrorMessage = $"Unable to rebuild content for event type '{businessEvent.EventType}'.";
                await dbContext.SaveChangesAsync(cancellationToken);
                processedCount++;
                continue;
            }

            ZoneSetting? zoneSetting = null;
            var scopeZoneId = ResolvePayloadZoneId(businessEvent.EventType, businessEvent.PayloadJson) ?? delivery.RecipientUser.ZoneId;
            if (scopeZoneId.HasValue)
            {
                if (!zoneSettingsByZoneId.TryGetValue(scopeZoneId.Value, out zoneSetting))
                {
                    zoneSetting = await dbContext.ZoneSettings
                        .AsNoTracking()
                        .FirstOrDefaultAsync(z => z.ZoneId == scopeZoneId.Value, cancellationToken);
                    if (zoneSetting is not null)
                    {
                        zoneSettingsByZoneId[scopeZoneId.Value] = zoneSetting;
                    }
                }
            }

            prefsByUserId.TryGetValue(delivery.RecipientUserId, out var userPref);
            var effectivePrefs = NotificationPreferenceResolver.Resolve(enterpriseSetting, zoneSetting, userPref);

            await ExecuteChannelAttemptAsync(
                delivery,
                delivery.RecipientUser,
                content,
                effectivePrefs,
                timeProvider.GetUtcNow().UtcDateTime,
                cancellationToken);

            processedCount++;
        }

        return processedCount;
    }

    private async Task<List<long>> ClaimPendingDeliveryIdsAsync(
        int batchSize,
        int maxAttempts,
        DateTime nowUtc,
        DateTime staleClaimCutoff,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        var candidates = await dbContext.NotificationDeliveries
            .FromSqlInterpolated($"""
                SELECT * FROM "NotificationDeliveries"
                WHERE "Channel" IN ('Email', 'Sms')
                  AND "Status" IN ('Pending', 'RetryableFailed')
                  AND "AttemptCount" < {maxAttempts}
                  AND ("NextAttemptAtUtc" IS NULL OR "NextAttemptAtUtc" <= {nowUtc})
                  AND ("ClaimedAtUtc" IS NULL OR "ClaimedAtUtc" <= {staleClaimCutoff})
                ORDER BY "CreatedAtUtc", "DeliveryId"
                FOR UPDATE SKIP LOCKED
                LIMIT {batchSize}
                """)
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            await transaction.RollbackAsync(cancellationToken);
            return [];
        }

        var claimedIds = new List<long>(candidates.Count);
        foreach (var item in candidates)
        {
            item.Status = "Processing";
            item.ClaimedAtUtc = nowUtc;
            claimedIds.Add(item.DeliveryId);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return claimedIds;
    }

    private async Task ProcessChannelDeliveryIfEligibleAsync(
        NotificationDelivery delivery,
        User recipient,
        RenderedNotificationContent content,
        EffectiveNotificationPreferences effectivePrefs,
        bool allowRetryDueNow,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (IsTerminalOrDispatchedStatus(delivery.Status))
        {
            return;
        }

        if (string.Equals(delivery.Status, "RetryableFailed", StringComparison.Ordinal))
        {
            var maxAttempts = deliveryOptionsAccessor.Value.MaxAttempts;
            if (!allowRetryDueNow ||
                delivery.AttemptCount >= maxAttempts ||
                (delivery.NextAttemptAtUtc.HasValue && delivery.NextAttemptAtUtc.Value > nowUtc))
            {
                return;
            }
        }
        else if (!string.Equals(delivery.Status, "Pending", StringComparison.Ordinal))
        {
            return;
        }

        await ExecuteChannelAttemptAsync(
            delivery,
            recipient,
            content,
            effectivePrefs,
            nowUtc,
            cancellationToken);
    }

    private async Task ExecuteChannelAttemptAsync(
        NotificationDelivery delivery,
        User recipient,
        RenderedNotificationContent content,
        EffectiveNotificationPreferences effectivePrefs,
        DateTime attemptUtc,
        CancellationToken cancellationToken)
    {
        var maxAttempts = deliveryOptionsAccessor.Value.MaxAttempts;
        var retryIntervalSeconds = deliveryOptionsAccessor.Value.RetryIntervalSeconds;

        if (string.Equals(delivery.Channel, "Email", StringComparison.Ordinal))
        {
            if (!effectivePrefs.EmailEnabled)
            {
                delivery.Status = "SuppressedByPreference";
                delivery.ClaimedAtUtc = null;
                delivery.NextAttemptAtUtc = null;
                delivery.ErrorMessage = "Suppressed by active email notification preferences.";
                await dbContext.SaveChangesAsync(cancellationToken);
                return;
            }

            if (string.IsNullOrWhiteSpace(recipient.Email))
            {
                delivery.Status = "TerminalFailed";
                delivery.ClaimedAtUtc = null;
                delivery.NextAttemptAtUtc = null;
                delivery.LastAttemptAtUtc = attemptUtc;
                delivery.AttemptCount += 1;
                delivery.ErrorMessage = "Recipient email address is missing.";
                await dbContext.SaveChangesAsync(cancellationToken);
                return;
            }

            delivery.AttemptCount += 1;
            delivery.LastAttemptAtUtc = attemptUtc;
            delivery.ClaimedAtUtc = null;

            try
            {
                var emailResult = await notificationEmailSender.SendNotificationEmailAsync(
                    recipient.Email,
                    recipient.FullName,
                    content.EmailSubject,
                    content.EmailHtmlBody,
                    content.EmailPlainTextBody,
                    cancellationToken);

                if (emailResult.Succeeded &&
                    string.Equals(emailResult.DeliveryStatus, EmailDeliveryStatuses.SimulatedInDevelopment, StringComparison.Ordinal))
                {
                    delivery.Status = "Simulated";
                    delivery.NextAttemptAtUtc = null;
                    delivery.ErrorMessage = emailResult.ErrorMessage;
                }
                else if (emailResult.Succeeded)
                {
                    delivery.Status = "ProviderAccepted";
                    delivery.ProviderAcceptedAtUtc = attemptUtc;
                    delivery.NextAttemptAtUtc = null;
                    delivery.ErrorMessage = null;
                }
                else
                {
                    MarkFailedEmailAttempt(delivery, attemptUtc, maxAttempts, retryIntervalSeconds, emailResult.ErrorMessage);
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex,
                    "Notification email delivery attempt {Attempt}/{MaxAttempts} threw for DeliveryId={DeliveryId}, EventId={EventId}.",
                    delivery.AttemptCount,
                    maxAttempts,
                    delivery.DeliveryId,
                    delivery.EventId);
                MarkFailedEmailAttempt(delivery, attemptUtc, maxAttempts, retryIntervalSeconds, ex.Message);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        if (string.Equals(delivery.Channel, "Sms", StringComparison.Ordinal))
        {
            if (!effectivePrefs.SmsEnabled)
            {
                delivery.Status = "SuppressedByPreference";
                delivery.ClaimedAtUtc = null;
                delivery.NextAttemptAtUtc = null;
                delivery.ErrorMessage = "Suppressed by active SMS notification preferences.";
                await dbContext.SaveChangesAsync(cancellationToken);
                return;
            }

            delivery.AttemptCount += 1;
            delivery.LastAttemptAtUtc = attemptUtc;
            delivery.ClaimedAtUtc = null;

            try
            {
                var smsResult = await smsSender.SendAsync(
                    recipient.PhoneNumber ?? string.Empty,
                    content.SmsBody,
                    content.SmsTemplateId,
                    cancellationToken);

                if (smsResult.Accepted && smsResult.IsSimulated)
                {
                    delivery.Status = "Simulated";
                    delivery.ProviderMessageId = smsResult.ProviderMessageId;
                    delivery.ProviderAcceptedAtUtc = attemptUtc;
                    delivery.NextAttemptAtUtc = null;
                    delivery.ErrorMessage = null;
                }
                else if (smsResult.Accepted)
                {
                    delivery.Status = "ProviderAccepted";
                    delivery.ProviderMessageId = smsResult.ProviderMessageId;
                    delivery.ProviderAcceptedAtUtc = attemptUtc;
                    delivery.NextAttemptAtUtc = null;
                    delivery.ErrorMessage = null;
                }
                else
                {
                    MarkFailedSmsAttempt(
                        delivery,
                        attemptUtc,
                        maxAttempts,
                        retryIntervalSeconds,
                        smsResult.IsRetryable,
                        smsResult.ErrorMessage ?? smsResult.ErrorCode ?? "SMS delivery failed.");
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogWarning(
                    ex,
                    "Notification SMS delivery attempt {Attempt}/{MaxAttempts} threw for DeliveryId={DeliveryId}, EventId={EventId}.",
                    delivery.AttemptCount,
                    maxAttempts,
                    delivery.DeliveryId,
                    delivery.EventId);
                MarkFailedSmsAttempt(delivery, attemptUtc, maxAttempts, retryIntervalSeconds, isRetryable: true, ex.Message);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
        }
    }

    private static void MarkFailedEmailAttempt(
        NotificationDelivery delivery,
        DateTime attemptUtc,
        int maxAttempts,
        int retryIntervalSeconds,
        string? rawError)
    {
        var safeError = TruncateError(rawError, "Email delivery failed.");
        if (delivery.AttemptCount >= maxAttempts)
        {
            delivery.Status = "TerminalFailed";
            delivery.NextAttemptAtUtc = null;
        }
        else
        {
            delivery.Status = "RetryableFailed";
            delivery.NextAttemptAtUtc = attemptUtc.AddSeconds(retryIntervalSeconds * Math.Max(1, delivery.AttemptCount));
        }

        delivery.ErrorMessage = safeError;
    }

    private static void MarkFailedSmsAttempt(
        NotificationDelivery delivery,
        DateTime attemptUtc,
        int maxAttempts,
        int retryIntervalSeconds,
        bool isRetryable,
        string? rawError)
    {
        var safeError = TruncateError(rawError, "SMS delivery failed.");
        if (!isRetryable || delivery.AttemptCount >= maxAttempts)
        {
            delivery.Status = "TerminalFailed";
            delivery.NextAttemptAtUtc = null;
        }
        else
        {
            delivery.Status = "RetryableFailed";
            delivery.NextAttemptAtUtc = attemptUtc.AddSeconds(retryIntervalSeconds * Math.Max(1, delivery.AttemptCount));
        }

        delivery.ErrorMessage = safeError;
    }

    private async Task<(Notification Notification, bool CreatedNew)> EnsureInAppNotificationAsync(
        string eventId,
        int userId,
        RenderedNotificationContent content,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.Notifications
            .FirstOrDefaultAsync(n => n.EventId == eventId && n.UserId == userId, cancellationToken);
        if (existing is not null)
        {
            return (existing, false);
        }

        var created = new Notification
        {
            UserId = userId,
            Title = content.Title,
            Message = content.Message,
            Type = content.NotificationType,
            IsRead = false,
            EventId = eventId,
            RelatedEntityType = content.RelatedEntityType,
            RelatedEntityId = content.RelatedEntityId,
            CreatedAt = nowUtc
        };

        dbContext.Notifications.Add(created);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return (created, true);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            dbContext.Entry(created).State = EntityState.Detached;
            var reloaded = await dbContext.Notifications
                .FirstAsync(n => n.EventId == eventId && n.UserId == userId, cancellationToken);
            return (reloaded, false);
        }
    }

    private async Task<NotificationDelivery> EnsureDeliveryRowAsync(
        string eventId,
        int recipientUserId,
        int notificationId,
        string notificationType,
        string channel,
        string initialStatus,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var existing = await dbContext.NotificationDeliveries
            .FirstOrDefaultAsync(
                d => d.EventId == eventId && d.RecipientUserId == recipientUserId && d.Channel == channel,
                cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var isImmediateInApp = string.Equals(channel, "InApp", StringComparison.Ordinal) &&
            string.Equals(initialStatus, "ConfirmedDelivered", StringComparison.Ordinal);

        var created = new NotificationDelivery
        {
            NotificationId = notificationId,
            EventId = eventId,
            RecipientUserId = recipientUserId,
            NotificationType = notificationType,
            Channel = channel,
            Status = initialStatus,
            AttemptCount = isImmediateInApp ? 1 : 0,
            LastAttemptAtUtc = isImmediateInApp ? nowUtc : null,
            ConfirmedDeliveredAtUtc = isImmediateInApp ? nowUtc : null,
            CreatedAtUtc = nowUtc
        };

        dbContext.NotificationDeliveries.Add(created);
        try
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            return created;
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            dbContext.Entry(created).State = EntityState.Detached;
            return await dbContext.NotificationDeliveries
                .FirstAsync(
                    d => d.EventId == eventId && d.RecipientUserId == recipientUserId && d.Channel == channel,
                    cancellationToken);
        }
    }

    private async Task<List<ScopedRecipient>> ResolveScopedRecipientsAsync(
        string eventType,
        string payloadJson,
        CancellationToken cancellationToken)
    {
        var recipients = new List<ScopedRecipient>();

        switch (eventType)
        {
            case "BillGenerated":
            {
                var payload = JsonSerializer.Deserialize<BillGeneratedPayload>(payloadJson, JsonOptions);
                if (payload is null) break;
                var bill = await dbContext.Bills
                    .AsNoTracking()
                    .Where(b => b.BillId == payload.BillId && b.MeterId == payload.MeterId && b.UserId == payload.UserId)
                    .Select(b => new { b.UserId, b.Meter.ZoneId })
                    .FirstOrDefaultAsync(cancellationToken);
                if (bill is null) break;

                var user = await dbContext.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == bill.UserId && u.Status == "Active", cancellationToken);
                if (user is not null)
                {
                    recipients.Add(new ScopedRecipient(user, bill.ZoneId, IsZoneAdminAlertCopy: false));
                }
                break;
            }
            case "BillDueSoon":
            {
                var payload = JsonSerializer.Deserialize<BillDueSoonPayload>(payloadJson, JsonOptions);
                if (payload is null) break;
                var bill = await dbContext.Bills
                    .AsNoTracking()
                    .Where(b => b.BillId == payload.BillId && b.MeterId == payload.MeterId && b.UserId == payload.UserId)
                    .Select(b => new { b.UserId, b.Meter.ZoneId })
                    .FirstOrDefaultAsync(cancellationToken);
                if (bill is null) break;

                var user = await dbContext.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == bill.UserId && u.Status == "Active", cancellationToken);
                if (user is not null)
                {
                    recipients.Add(new ScopedRecipient(user, bill.ZoneId, IsZoneAdminAlertCopy: false));
                }
                break;
            }
            case "BillOverdue":
            {
                var payload = JsonSerializer.Deserialize<BillOverduePayload>(payloadJson, JsonOptions);
                if (payload is null) break;
                var bill = await dbContext.Bills
                    .AsNoTracking()
                    .Where(b => b.BillId == payload.BillId && b.MeterId == payload.MeterId && b.UserId == payload.UserId)
                    .Select(b => new { b.UserId, b.Meter.ZoneId })
                    .FirstOrDefaultAsync(cancellationToken);
                if (bill is null) break;

                var user = await dbContext.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == bill.UserId && u.Status == "Active", cancellationToken);
                if (user is not null)
                {
                    recipients.Add(new ScopedRecipient(user, bill.ZoneId, IsZoneAdminAlertCopy: false));
                }
                break;
            }
            case "PaymentCompleted":
            {
                var payload = JsonSerializer.Deserialize<PaymentCompletedPayload>(payloadJson, JsonOptions);
                if (payload is null) break;
                var tx = await dbContext.PaymentTransactions
                    .AsNoTracking()
                    .Where(t => t.PaymentTransactionId == payload.PaymentTransactionId && t.BillId == payload.BillId && t.UserId == payload.UserId)
                    .Select(t => new { t.UserId, t.Bill.Meter.ZoneId })
                    .FirstOrDefaultAsync(cancellationToken);
                if (tx is null) break;

                var user = await dbContext.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == tx.UserId && u.Status == "Active", cancellationToken);
                if (user is not null)
                {
                    recipients.Add(new ScopedRecipient(user, tx.ZoneId, IsZoneAdminAlertCopy: false));
                }
                break;
            }
            case "PaymentFailed":
            {
                var payload = JsonSerializer.Deserialize<PaymentFailedPayload>(payloadJson, JsonOptions);
                if (payload is null) break;
                var tx = await dbContext.PaymentTransactions
                    .AsNoTracking()
                    .Where(t => t.PaymentTransactionId == payload.PaymentTransactionId && t.BillId == payload.BillId && t.UserId == payload.UserId)
                    .Select(t => new { t.UserId, t.Bill.Meter.ZoneId })
                    .FirstOrDefaultAsync(cancellationToken);
                if (tx is null) break;

                var user = await dbContext.Users
                    .AsNoTracking()
                    .FirstOrDefaultAsync(u => u.Id == tx.UserId && u.Status == "Active", cancellationToken);
                if (user is not null)
                {
                    recipients.Add(new ScopedRecipient(user, tx.ZoneId, IsZoneAdminAlertCopy: false));
                }
                break;
            }
            case "AlertCreated":
            {
                var payload = JsonSerializer.Deserialize<AlertCreatedPayload>(payloadJson, JsonOptions);
                if (payload is null) break;

                var alertInfo = await dbContext.Alerts
                    .AsNoTracking()
                    .Where(a => a.AlertId == payload.AlertId && a.ZoneId == payload.ZoneId)
                    .Select(a => new
                    {
                        a.ZoneId,
                        a.MeterId,
                        OwnerUserId = a.Meter != null ? (int?)a.Meter.OwnerUserId : null
                    })
                    .FirstOrDefaultAsync(cancellationToken);
                if (alertInfo is null) break;

                var addedUserIds = new HashSet<int>();

                var ownerUserId = alertInfo.OwnerUserId ?? payload.OwnerUserId;
                if (ownerUserId.HasValue)
                {
                    var owner = await dbContext.Users
                        .AsNoTracking()
                        .FirstOrDefaultAsync(
                            u => u.Id == ownerUserId.Value && u.Status == "Active" && u.ZoneId == alertInfo.ZoneId,
                            cancellationToken);
                    if (owner is not null && addedUserIds.Add(owner.Id))
                    {
                        recipients.Add(new ScopedRecipient(owner, alertInfo.ZoneId, IsZoneAdminAlertCopy: false));
                    }
                }

                if (string.Equals(payload.Severity, "Critical", StringComparison.OrdinalIgnoreCase))
                {
                    var zoneAdminIds = await dbContext.UserRoles
                        .AsNoTracking()
                        .Join(
                            dbContext.Roles.AsNoTracking().Where(r => r.Name == MdmsRoles.ZoneAdmin),
                            ur => ur.RoleId,
                            r => r.Id,
                            (ur, _) => ur.UserId)
                        .ToListAsync(cancellationToken);

                    if (zoneAdminIds.Count > 0)
                    {
                        var zoneAdmins = await dbContext.Users
                            .AsNoTracking()
                            .Where(u => zoneAdminIds.Contains(u.Id) && u.Status == "Active" && u.ZoneId == alertInfo.ZoneId)
                            .OrderBy(u => u.Id)
                            .ToListAsync(cancellationToken);

                        foreach (var admin in zoneAdmins)
                        {
                            if (addedUserIds.Add(admin.Id))
                            {
                                recipients.Add(new ScopedRecipient(admin, alertInfo.ZoneId, IsZoneAdminAlertCopy: true));
                            }
                        }
                    }
                }
                break;
            }
        }

        return recipients;
    }

    private async Task<bool> IsZoneAdminRecipientAsync(int userId, CancellationToken cancellationToken)
        => await dbContext.UserRoles
            .AsNoTracking()
            .Where(ur => ur.UserId == userId)
            .Join(
                dbContext.Roles.AsNoTracking().Where(r => r.Name == MdmsRoles.ZoneAdmin),
                ur => ur.RoleId,
                r => r.Id,
                (ur, r) => r.Id)
            .AnyAsync(cancellationToken);

    private static int? ResolvePayloadZoneId(string eventType, string payloadJson)
    {
        try
        {
            return eventType switch
            {
                "BillGenerated" => JsonSerializer.Deserialize<BillGeneratedPayload>(payloadJson, JsonOptions)?.ZoneId,
                "BillDueSoon" => JsonSerializer.Deserialize<BillDueSoonPayload>(payloadJson, JsonOptions)?.ZoneId,
                "BillOverdue" => JsonSerializer.Deserialize<BillOverduePayload>(payloadJson, JsonOptions)?.ZoneId,
                "PaymentCompleted" => JsonSerializer.Deserialize<PaymentCompletedPayload>(payloadJson, JsonOptions)?.ZoneId,
                "AlertCreated" => JsonSerializer.Deserialize<AlertCreatedPayload>(payloadJson, JsonOptions)?.ZoneId,
                _ => null
            };
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private async Task PublishRealtimeNotificationBestEffortAsync(
        int userId,
        int notificationId,
        Guid correlationId,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        if (realtimeNotifier is null)
        {
            return;
        }

        try
        {
            await realtimeNotifier.PublishInvalidationAsync(
                new RealtimeInvalidationEvent(
                    EventType: "NotificationUpdated",
                    ScopeType: "user",
                    ScopeId: userId,
                    EntityId: notificationId,
                    OccurredAtUtc: nowUtc,
                    CorrelationId: correlationId),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogDebug(
                ex,
                "Best-effort SignalR NotificationUpdated invalidation skipped/failed for UserId={UserId}, NotificationId={NotificationId}.",
                userId,
                notificationId);
        }
    }

    private static bool IsTerminalOrDispatchedStatus(string status) => status switch
    {
        "ConfirmedDelivered" => true,
        "ProviderAccepted" => true,
        "Simulated" => true,
        "TerminalFailed" => true,
        "SuppressedByPreference" => true,
        _ => false
    };

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.UniqueViolation;

    private static string TruncateError(string? value, string fallback)
    {
        var source = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        return source.Length <= 500 ? source : string.Concat(source[..497], "...");
    }
}
