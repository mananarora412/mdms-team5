using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

public sealed record SeedValidationResult(
    bool Passed,
    IReadOnlyList<string> SummaryLines,
    IReadOnlyList<string> Failures);

/// <summary>
/// Repeatable Phase 1 seed data count and integrity validator.
/// </summary>
public static class MdmsSeedValidator
{
    public static async Task<SeedValidationResult> ValidateAsync(
        MdmsDbContext context,
        CancellationToken cancellationToken = default)
    {
        var summary = new List<string>();
        var failures = new List<string>();

        var zoneCount = await context.Zones.CountAsync(cancellationToken);
        var zoneAdminCount = await context.Users.CountAsync(u => u.Role == "ZoneAdmin", cancellationToken);
        var consumerCount = await context.Users.CountAsync(u => u.Role == "Consumer", cancellationToken);
        var enterpriseAdminCount = await context.Users.CountAsync(u => u.Role == "EnterpriseAdmin" && u.ZoneId == null, cancellationToken);
        var userCount = await context.Users.CountAsync(cancellationToken);
        var meterCount = await context.Meters.CountAsync(cancellationToken);
        var billCount = await context.Bills.CountAsync(cancellationToken);
        var billDayCount = await context.BillDays.CountAsync(cancellationToken);
        var readingCount = await context.MeterReadings.CountAsync(cancellationToken);
        var alertCount = await context.Alerts.CountAsync(cancellationToken);
        var notificationCount = await context.Notifications.CountAsync(cancellationToken);
        var auditLogCount = await context.AuditLogs.CountAsync(cancellationToken);
        var zoneSettingCount = await context.ZoneSettings.CountAsync(cancellationToken);
        var enterpriseSettingCount = await context.EnterpriseSettings.CountAsync(cancellationToken);
        var prefCount = await context.UserNotificationPreferences.CountAsync(cancellationToken);
        var historyCount = await context.UserStatusHistories.CountAsync(cancellationToken);

        summary.Add($"Counts: Zones={zoneCount}, ZoneAdmins={zoneAdminCount}, Consumers={consumerCount}, EnterpriseAdmins={enterpriseAdminCount}, Meters={meterCount}");
        summary.Add($"Counts: Bills={billCount}, BillDays={billDayCount}, MeterReadings={readingCount}, Alerts={alertCount}, Notifications={notificationCount}, AuditLogs={auditLogCount}");
        summary.Add($"Counts: ZoneSettings={zoneSettingCount}, EnterpriseSettings={enterpriseSettingCount}, UserNotificationPreferences={prefCount}, UserStatusHistories={historyCount}");

        if (zoneCount < 4) failures.Add($"Expected >= 4 Zones, found {zoneCount}.");
        if (zoneAdminCount < zoneCount) failures.Add($"Expected >= {zoneCount} ZoneAdmins, found {zoneAdminCount}.");
        if (consumerCount < 48) failures.Add($"Expected >= 48 Consumers, found {consumerCount}.");
        if (enterpriseAdminCount < 1) failures.Add($"Expected >= 1 EnterpriseAdmin with ZoneId=null, found {enterpriseAdminCount}.");
        if (meterCount < 60) failures.Add($"Expected >= 60 Meters, found {meterCount}.");
        if (billCount < 576) failures.Add($"Expected >= 576 Bills, found {billCount}.");
        if (alertCount < 20) failures.Add($"Expected >= 20 Alerts, found {alertCount}.");
        if (notificationCount < 15) failures.Add($"Expected >= 15 Notifications, found {notificationCount}.");
        if (auditLogCount < 30) failures.Add($"Expected >= 30 AuditLogs, found {auditLogCount}.");
        if (zoneSettingCount != zoneCount) failures.Add($"Expected ZoneSettings ({zoneSettingCount}) == Zones ({zoneCount}).");
        if (enterpriseSettingCount < 1) failures.Add($"Expected >= 1 EnterpriseSetting, found {enterpriseSettingCount}.");
        if (prefCount < userCount) failures.Add($"Expected UserNotificationPreferences ({prefCount}) >= Users ({userCount}).");
        if (historyCount < userCount) failures.Add($"Expected UserStatusHistories ({historyCount}) >= Users ({userCount}).");

        // Consumers per zone >= 12
        var consumersPerZone = await context.Users
            .Where(u => u.Role == "Consumer")
            .GroupBy(u => u.ZoneId)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        if (consumersPerZone.Any(z => z.ZoneId == null || z.Count < 12) || consumersPerZone.Count < zoneCount)
        {
            failures.Add("Not all zones have at least 12 consumers.");
        }

        // Multi-meter customers
        var multiMeterCustomers = await context.Meters
            .GroupBy(m => m.OwnerUserId)
            .CountAsync(g => g.Count() > 1, cancellationToken);
        summary.Add($"Multi-meter customers: {multiMeterCustomers}");
        if (multiMeterCustomers < 1) failures.Add("Expected at least 1 customer owning multiple meters.");

        // Zone admin assignments
        var invalidZoneAdmins = await context.Zones
            .Where(z => z.AdminUserId == null || z.AdminUser!.Role != "ZoneAdmin" || z.AdminUser.ZoneId != z.ZoneId)
            .CountAsync(cancellationToken);
        if (invalidZoneAdmins > 0) failures.Add($"Found {invalidZoneAdmins} zones with missing or mismatched ZoneAdmin.");

        // Meter owner-zone consistency
        var mismatchedMeters = await context.Meters
            .Where(m => m.User.ZoneId != m.ZoneId)
            .CountAsync(cancellationToken);
        if (mismatchedMeters > 0) failures.Add($"Found {mismatchedMeters} meters where OwnerUser.ZoneId != Meter.ZoneId.");

        // Bill status diversity
        var billStatuses = await context.Bills.Select(b => b.Status).Distinct().ToListAsync(cancellationToken);
        foreach (var required in new[] { "Paid", "Pending", "Overdue" })
        {
            if (!billStatuses.Contains(required)) failures.Add($"Missing Bill status '{required}'.");
        }

        // Bill-day totals reconciliation
        var mismatchedBills = await context.Bills
            .Select(b => new
            {
                b.BillId,
                b.TotalAmount,
                DayCostSum = b.BillDays.Sum(d => (decimal?)d.Cost) ?? 0m,
                DayCount = b.BillDays.Count
            })
            .Where(x => x.DayCount == 0 || Math.Abs(x.TotalAmount - x.DayCostSum) > 0.01m)
            .CountAsync(cancellationToken);
        summary.Add($"Bills with mismatched BillDay cost sums: {mismatchedBills}");
        if (mismatchedBills > 0) failures.Add($"Found {mismatchedBills} bills where TotalAmount != SUM(BillDays.Cost) or BillDays is empty.");

        // Reading coverage: at least 12 distinct months for at least 1 meter & >= 24 hourly readings in 1 day
        var readingTimes = await context.MeterReadings
            .AsNoTracking()
            .Select(r => new { r.MeterId, r.ReadingTime })
            .ToListAsync(cancellationToken);

        var maxMonthsForMeter = readingTimes
            .GroupBy(r => r.MeterId)
            .Select(g => g.Select(r => (r.ReadingTime.Year, r.ReadingTime.Month)).Distinct().Count())
            .DefaultIfEmpty(0)
            .Max();
        var maxReadingsInDay = readingTimes
            .GroupBy(r => (r.MeterId, r.ReadingTime.Date))
            .Select(g => g.Count())
            .DefaultIfEmpty(0)
            .Max();
        summary.Add($"Max distinct reading months for a meter: {maxMonthsForMeter}; max readings in a single day: {maxReadingsInDay}");
        if (maxMonthsForMeter < 12) failures.Add($"Expected >= 12 distinct months of MeterReadings for at least one meter, found {maxMonthsForMeter}.");
        if (maxReadingsInDay < 24) failures.Add($"Expected >= 24 hourly readings in a single day, found {maxReadingsInDay}.");

        // Notification read/unread diversity
        var hasUnread = await context.Notifications.AnyAsync(n => !n.IsRead, cancellationToken);
        var hasRead = await context.Notifications.AnyAsync(n => n.IsRead, cancellationToken);
        if (!hasUnread || !hasRead) failures.Add("Notifications must include both read and unread items.");

        // Demo identities summary
        var demoUsers = await context.Users
            .Where(u => u.Email.EndsWith("@example.com"))
            .Where(u => u.Role != "Consumer" || u.UserId == 2)
            .OrderBy(u => u.UserId)
            .Select(u => new { u.UserId, u.Role, u.ZoneId, u.FullName, u.Email })
            .ToListAsync(cancellationToken);
        foreach (var du in demoUsers)
        {
            summary.Add($"DemoIdentity: UserId={du.UserId}, Role={du.Role}, ZoneId={du.ZoneId?.ToString() ?? "null"}, Name={du.FullName}, Email={du.Email}");
        }

        return new SeedValidationResult(failures.Count == 0, summary, failures);
    }
}
