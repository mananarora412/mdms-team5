using MDMS.Application.Billing;
using MDMS.Application.Configuration;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Scans unpaid Pending bills within the configured business-timezone reminder window
/// and stages deduplicated BillDueSoon BusinessEvents (S01).
/// </summary>
public sealed class DueReminderScanner(
    MdmsDbContext dbContext,
    IBusinessEventPublisher businessEventPublisher,
    IOptions<NotificationDeliveryOptions> deliveryOptionsAccessor,
    TimeProvider timeProvider,
    ILogger<DueReminderScanner> logger) : IDueReminderScanner
{
    public async Task<int> ScanAndStageDueSoonRemindersAsync(CancellationToken cancellationToken = default)
    {
        var options = deliveryOptionsAccessor.Value;
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        var configuredTimeZone = await dbContext.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(s => s.SettingId)
            .Select(s => s.TimeZone)
            .FirstOrDefaultAsync(cancellationToken);

        var businessTz = BillingPeriodHelper.ResolveTimeZoneOrDefault(configuredTimeZone);
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utcNow, DateTimeKind.Utc), businessTz);
        var businessToday = DateOnly.FromDateTime(localNow);
        var reminderWindowEnd = businessToday.AddDays(Math.Max(0, options.DueReminderDaysBefore));

        var dueBills = await dbContext.Bills
            .AsNoTracking()
            .Where(b => b.Status == "Pending"
                && b.DueDate >= businessToday
                && b.DueDate <= reminderWindowEnd
                && b.User.Status == "Active")
            .OrderBy(b => b.DueDate)
            .ThenBy(b => b.BillId)
            .Select(b => new
            {
                b.BillId,
                b.MeterId,
                b.UserId,
                b.Meter.ZoneId,
                b.BillingMonth,
                b.TotalAmount,
                b.Currency,
                b.DueDate
            })
            .Take(Math.Max(1, options.BatchSize))
            .ToListAsync(cancellationToken);

        if (dueBills.Count == 0)
        {
            return 0;
        }

        var candidateEventIds = dueBills
            .Select(b => $"bill-due-soon:{b.BillId}:{b.DueDate:yyyyMMdd}")
            .ToArray();

        var existingEventIds = await dbContext.BusinessEvents
            .AsNoTracking()
            .Where(e => candidateEventIds.Contains(e.EventId))
            .Select(e => e.EventId)
            .ToHashSetAsync(StringComparer.Ordinal, cancellationToken);

        var stagedCount = 0;

        foreach (var bill in dueBills)
        {
            var eventId = $"bill-due-soon:{bill.BillId}:{bill.DueDate:yyyyMMdd}";
            if (existingEventIds.Contains(eventId))
            {
                continue;
            }

            var daysUntilDue = bill.DueDate.DayNumber - businessToday.DayNumber;
            businessEventPublisher.Stage(new BusinessEventEnvelope<BillDueSoonPayload>(
                EventId: eventId,
                EventType: "BillDueSoon",
                SchemaVersion: 1,
                OccurredAtUtc: utcNow,
                CorrelationId: Guid.NewGuid(),
                Payload: new BillDueSoonPayload(
                    BillId: bill.BillId,
                    MeterId: bill.MeterId,
                    UserId: bill.UserId,
                    ZoneId: bill.ZoneId,
                    BillingMonth: bill.BillingMonth,
                    TotalAmount: bill.TotalAmount,
                    Currency: bill.Currency,
                    DueDate: bill.DueDate,
                    DaysUntilDue: daysUntilDue)));

            stagedCount++;
        }

        if (stagedCount > 0)
        {
            await dbContext.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "Staged {Count} BillDueSoon BusinessEvent(s) for due dates {Today}..{WindowEnd}.",
                stagedCount,
                businessToday,
                reminderWindowEnd);
        }

        return stagedCount;
    }
}
