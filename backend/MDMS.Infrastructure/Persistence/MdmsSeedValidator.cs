using MDMS.Domain.Constants;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

public sealed record SeedValidationResult(
    bool Passed,
    IReadOnlyList<string> SummaryLines,
    IReadOnlyList<string> Failures);

/// <summary>
/// Repeatable seed data count and integrity validator for unified Identity and Phase 2 schema additions.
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
        var zoneAdminCount = await context.Users.CountAsync(u =>
            context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.ZoneAdmin)),
            cancellationToken);
        var consumerCount = await context.Users.CountAsync(u =>
            context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)),
            cancellationToken);
        var enterpriseAdminCount = await context.Users.CountAsync(u =>
            u.ZoneId == null &&
            context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.EnterpriseAdmin)),
            cancellationToken);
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

        var seededZoneNames = new[] { "Mangalore", "Udupi", "Surathkal", "Mulki" };
        var seededZoneIds = await context.Zones
            .Where(z => seededZoneNames.Contains(z.ZoneName))
            .Select(z => z.ZoneId)
            .ToListAsync(cancellationToken);

        if (zoneCount < 4) failures.Add($"Expected >= 4 Zones, found {zoneCount}.");
        if (zoneAdminCount < 4) failures.Add($"Expected >= 4 ZoneAdmins, found {zoneAdminCount}.");
        if (consumerCount < 48) failures.Add($"Expected >= 48 Consumers, found {consumerCount}.");
        if (enterpriseAdminCount < 1) failures.Add($"Expected >= 1 EnterpriseAdmin with ZoneId=null, found {enterpriseAdminCount}.");
        if (meterCount < 60) failures.Add($"Expected >= 60 Meters, found {meterCount}.");
        if (billCount < 576) failures.Add($"Expected >= 576 Bills, found {billCount}.");
        if (alertCount < 20) failures.Add($"Expected >= 20 Alerts, found {alertCount}.");
        if (notificationCount < 15) failures.Add($"Expected >= 15 Notifications, found {notificationCount}.");
        if (auditLogCount < 30) failures.Add($"Expected >= 30 AuditLogs, found {auditLogCount}.");
        if (zoneSettingCount < zoneCount) failures.Add($"Expected ZoneSettings ({zoneSettingCount}) >= Zones ({zoneCount}); {zoneCount - zoneSettingCount} zone(s) missing ZoneSetting.");
        if (enterpriseSettingCount < 1) failures.Add($"Expected >= 1 EnterpriseSetting, found {enterpriseSettingCount}.");
        if (prefCount < 53) failures.Add($"Expected >= 53 UserNotificationPreferences for seeded users, found {prefCount}.");
        if (historyCount < userCount) failures.Add($"Expected UserStatusHistories ({historyCount}) >= Users ({userCount}).");

        // Identity single-role invariant & password hashes
        var usersWithoutSingleRole = await context.Users
            .CountAsync(u => context.UserRoles.Count(ur => ur.UserId == u.Id) != 1, cancellationToken);
        if (usersWithoutSingleRole > 0) failures.Add($"Found {usersWithoutSingleRole} users without exactly 1 Identity role.");

        var usersWithoutPasswordHash = await context.Users
            .CountAsync(u => string.IsNullOrEmpty(u.PasswordHash) && u.Status != "Pending", cancellationToken);
        if (usersWithoutPasswordHash > 0) failures.Add($"Found {usersWithoutPasswordHash} non-pending users missing PasswordHash.");

        // Zone coordinates (seeded zones require coordinates; any provided coordinates must be in valid range)
        var invalidZoneCoords = await context.Zones
            .CountAsync(z =>
                (seededZoneIds.Contains(z.ZoneId) && (z.Latitude == null || z.Longitude == null)) ||
                (z.Latitude != null && (z.Latitude < -90m || z.Latitude > 90m)) ||
                (z.Longitude != null && (z.Longitude < -180m || z.Longitude > 180m)),
                cancellationToken);
        if (invalidZoneCoords > 0) failures.Add($"Found {invalidZoneCoords} zones with missing seeded coordinates or out-of-range coordinates.");

        // Every consumer must belong to a zone (data-integrity invariant)
        var consumersWithoutZone = await context.Users
            .CountAsync(u =>
                u.ZoneId == null &&
                context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)),
                cancellationToken);
        if (consumersWithoutZone > 0) failures.Add($"Found {consumersWithoutZone} consumers with ZoneId=null.");

        // Seeded zones must have at least 12 consumers each (demo seed expectation; user-created zones may have fewer)
        var consumersPerSeededZone = await context.Users
            .Where(u => u.ZoneId != null && seededZoneIds.Contains(u.ZoneId.Value) &&
                context.UserRoles.Any(ur => ur.UserId == u.Id && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)))
            .GroupBy(u => u.ZoneId!.Value)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);
        if (consumersPerSeededZone.Count < seededZoneIds.Count || consumersPerSeededZone.Any(z => z.Count < 12))
        {
            failures.Add("Not all seeded zones have at least 12 consumers.");
        }

        // Multi-meter customers
        var multiMeterCustomers = await context.Meters
            .GroupBy(m => m.OwnerUserId)
            .CountAsync(g => g.Count() > 1, cancellationToken);
        summary.Add($"Multi-meter customers: {multiMeterCustomers}");
        if (multiMeterCustomers < 1) failures.Add("Expected at least 1 customer owning multiple meters.");

        // Zone admin assignments (seeded zones require an admin; any assigned admin must be ZoneAdmin in that zone)
        var invalidZoneAdmins = await context.Zones
            .Where(z =>
                (seededZoneIds.Contains(z.ZoneId) && z.AdminUserId == null) ||
                (z.AdminUserId != null && (z.AdminUser!.ZoneId != z.ZoneId ||
                    !context.UserRoles.Any(ur => ur.UserId == z.AdminUserId && context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.ZoneAdmin)))))
            .CountAsync(cancellationToken);
        if (invalidZoneAdmins > 0) failures.Add($"Found {invalidZoneAdmins} zones with missing seeded ZoneAdmin or mismatched ZoneAdmin assignment.");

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
                PreLateTotal = b.TotalAmount - b.LateFee,
                DayCostSum = b.BillDays.Sum(d => (decimal?)d.Cost) ?? 0m,
                DayCount = b.BillDays.Count
            })
            .Where(x => x.DayCount == 0 || Math.Abs(x.PreLateTotal - x.DayCostSum) > 0.01m)
            .CountAsync(cancellationToken);
        summary.Add($"Bills with mismatched BillDay cost sums: {mismatchedBills}");
        if (mismatchedBills > 0) failures.Add($"Found {mismatchedBills} bills where (TotalAmount - LateFee) != SUM(BillDays.Cost) or BillDays is empty.");

        // Phase 3: Meter-level billing & mock payment consistency
        var invalidTariffModes = await context.Bills
            .CountAsync(b => b.TariffMode != "Slab" && b.TariffMode != "Fixed", cancellationToken);
        if (invalidTariffModes > 0) failures.Add($"Found {invalidTariffModes} bills with invalid TariffMode.");

        var paidBillsWithoutSucceededPayment = await context.Bills
            .CountAsync(b => b.Status == "Paid" && !b.PaymentTransactions.Any(p => p.Status == "Succeeded"), cancellationToken);
        if (paidBillsWithoutSucceededPayment > 0) failures.Add($"Found {paidBillsWithoutSucceededPayment} Paid bills without a Succeeded PaymentTransaction.");

        var unpaidBillsWithSucceededPayment = await context.Bills
            .CountAsync(b => b.Status != "Paid" && b.PaymentTransactions.Any(p => p.Status == "Succeeded"), cancellationToken);
        if (unpaidBillsWithSucceededPayment > 0) failures.Add($"Found {unpaidBillsWithSucceededPayment} non-Paid bills with a Succeeded PaymentTransaction.");

        // Phase 3: Default RolePermissions completeness & EnterpriseSettings tariff validity
        var rolePermissionCount = await context.RolePermissions.CountAsync(cancellationToken);
        if (rolePermissionCount < RolePermissionDefaults.Entries.Count)
        {
            failures.Add($"Expected >= {RolePermissionDefaults.Entries.Count} RolePermissions, found {rolePermissionCount}.");
        }

        var invalidEnterpriseSettings = await context.EnterpriseSettings
            .CountAsync(s => (s.TariffMode != "Slab" && s.TariffMode != "Fixed") || s.FixedTariffRate <= 0m, cancellationToken);
        if (invalidEnterpriseSettings > 0) failures.Add($"Found {invalidEnterpriseSettings} EnterpriseSettings with invalid TariffMode or FixedTariffRate.");

        // Reading coverage: at least 12 distinct months for at least 1 meter & >= 90 days of 24 hourly readings without double-counting
        var readingTimes = await context.MeterReadings
            .AsNoTracking()
            .Select(r => new { r.MeterId, r.ReadingTime })
            .ToListAsync(cancellationToken);

        var futureReadingCutoff = DateTime.UtcNow.AddMinutes(1);
        var futureReadingCount = readingTimes.Count(r => r.ReadingTime > futureReadingCutoff);
        if (futureReadingCount > 0) failures.Add($"Found {futureReadingCount} future MeterReadings after {futureReadingCutoff:O}.");

        var maxMonthsForMeter = readingTimes
            .GroupBy(r => r.MeterId)
            .Select(g => g.Select(r => (r.ReadingTime.Year, r.ReadingTime.Month)).Distinct().Count())
            .DefaultIfEmpty(0)
            .Max();
        var dayGroups = readingTimes
            .GroupBy(r => (r.MeterId, r.ReadingTime.Date))
            .Select(g => new { g.Key, Count = g.Count() })
            .ToList();
        var maxReadingsInDay = dayGroups.Select(g => g.Count).DefaultIfEmpty(0).Max();
        var hourlyDaysCount = dayGroups.Count(g => g.Count == 24);
        var overCountedDays = dayGroups.Count(g => g.Count > 24);

        summary.Add($"Max distinct reading months for a meter: {maxMonthsForMeter}; max readings in a single day: {maxReadingsInDay}; 24-hour days across meters: {hourlyDaysCount}");
        if (maxMonthsForMeter < 12) failures.Add($"Expected >= 12 distinct months of MeterReadings for at least one meter, found {maxMonthsForMeter}.");
        if (maxReadingsInDay < 24) failures.Add($"Expected >= 24 hourly readings in a single day, found {maxReadingsInDay}.");
        if (hourlyDaysCount < 90 * 12) failures.Add($"Expected >= {90 * 12} meter-days with 24 hourly readings (3+ months across 12 meters), found {hourlyDaysCount}.");
        if (overCountedDays > 0) failures.Add($"Found {overCountedDays} meter-days with > 24 readings (possible daily/hourly overlap).");

        // Notification read/unread diversity
        var hasUnread = await context.Notifications.AnyAsync(n => !n.IsRead, cancellationToken);
        var hasRead = await context.Notifications.AnyAsync(n => n.IsRead, cancellationToken);
        if (!hasUnread || !hasRead) failures.Add("Notifications must include both read and unread items.");

        // Alert lifecycle diversity
        var alertStatuses = await context.Alerts.Select(a => a.Status).Distinct().ToListAsync(cancellationToken);
        foreach (var required in new[] { "Open", "Acknowledged", "Resolved" })
        {
            if (!alertStatuses.Contains(required)) failures.Add($"Missing Alert status '{required}'.");
        }

        // Bulk command execution outcomes
        var bulkRequestCount = await context.BulkCommandRequests.CountAsync(cancellationToken);
        var meterCommandCount = await context.MeterCommands.CountAsync(cancellationToken);
        summary.Add($"BulkCommandRequests={bulkRequestCount}, MeterCommands={meterCommandCount}");
        if (bulkRequestCount < 3) failures.Add($"Expected >= 3 BulkCommandRequests, found {bulkRequestCount}.");
        if (meterCommandCount < 10) failures.Add($"Expected >= 10 MeterCommands, found {meterCommandCount}.");

        // Demo identities summary
        var demoUsers = await context.Users
            .Where(u => u.Email != null && u.Email.EndsWith("@example.com"))
            .OrderBy(u => u.Id)
            .Select(u => new
            {
                UserId = u.Id,
                Role = context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault() ?? string.Empty,
                u.ZoneId,
                u.FullName,
                u.Email
            })
            .Where(u => u.Role != MdmsRoles.Consumer || u.Email == "ananya.shenoy@example.com")
            .ToListAsync(cancellationToken);
        foreach (var du in demoUsers)
        {
            summary.Add($"DemoIdentity: UserId={du.UserId}, Role={du.Role}, ZoneId={du.ZoneId?.ToString() ?? "null"}, Name={du.FullName}, Email={du.Email}");
        }

        return new SeedValidationResult(failures.Count == 0, summary, failures);
    }
}
