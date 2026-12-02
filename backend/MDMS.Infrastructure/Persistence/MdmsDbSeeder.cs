using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

/// <summary>
/// Provider-independent development database seeder reproducing the MDMS Phase 1 baseline dataset.
/// </summary>
public static class MdmsDbSeeder
{
    public static async Task<bool> SeedAsync(MdmsDbContext context, CancellationToken cancellationToken = default)
    {
        var alreadySeeded = await context.Users
            .AnyAsync(u => u.Email.StartsWith("mdms.demo.") && u.Email.EndsWith("@example.com"), cancellationToken);

        if (alreadySeeded)
        {
            return false;
        }

        var nowUtc = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // 1. Zones
        var zoneDefinitions = new[]
        {
            (Name: "Mangalore", Slug: "mangalore", Pincode: "575001", PhonePrefix: "98765001", AdminPhone: "9876500001"),
            (Name: "Udupi", Slug: "udupi", Pincode: "576101", PhonePrefix: "98765002", AdminPhone: "9876500002"),
            (Name: "Surathkal", Slug: "surathkal", Pincode: "575014", PhonePrefix: "98765003", AdminPhone: "9876500003"),
            (Name: "Mulki", Slug: "mulki", Pincode: "574154", PhonePrefix: "98765004", AdminPhone: "9876500004")
        };

        var zones = zoneDefinitions.Select(z => new Zone
        {
            ZoneName = z.Name,
            Location = z.Name,
            Pincode = z.Pincode,
            Description = $"{z.Name} electricity distribution zone",
            Status = "Active",
            CreatedAt = nowUtc
        }).ToList();

        context.Zones.AddRange(zones);
        await context.SaveChangesAsync(cancellationToken);

        // 2. One ZoneAdmin and 12 Consumers per zone
        var zoneAdmins = new Dictionary<int, User>();
        var consumers = new List<(User User, int CustomerNo, string ZoneName)>();

        for (var i = 0; i < zones.Count; i++)
        {
            var zone = zones[i];
            var def = zoneDefinitions[i];

            var admin = new User
            {
                ZoneId = zone.ZoneId,
                FullName = $"{zone.ZoneName} Zone Admin",
                Email = $"mdms.demo.admin.{def.Slug}@example.com",
                Phone = def.AdminPhone,
                Role = "ZoneAdmin",
                Status = "Active",
                CreatedAt = nowUtc
            };
            context.Users.Add(admin);
            zoneAdmins[zone.ZoneId] = admin;

            for (var c = 1; c <= 12; c++)
            {
                var consumer = new User
                {
                    ZoneId = zone.ZoneId,
                    FullName = $"{zone.ZoneName} Customer {c:D2}",
                    Email = $"mdms.demo.{def.Slug}{c:D2}@example.com",
                    Phone = $"{def.PhonePrefix}{c:D2}",
                    Role = "Consumer",
                    Status = "Active",
                    CreatedAt = nowUtc
                };
                context.Users.Add(consumer);
                consumers.Add((consumer, c, zone.ZoneName));
            }
        }

        // 3. Enterprise Admin (not assigned to a single zone)
        var enterpriseAdmin = new User
        {
            ZoneId = null,
            FullName = "Enterprise Admin",
            Email = "mdms.demo.enterprise@example.com",
            Phone = "9876500099",
            Role = "EnterpriseAdmin",
            Status = "Active",
            CreatedAt = nowUtc
        };
        context.Users.Add(enterpriseAdmin);
        await context.SaveChangesAsync(cancellationToken);

        // 4. Link each zone to its admin
        foreach (var zone in zones)
        {
            zone.AdminUserId = zoneAdmins[zone.ZoneId].UserId;
        }
        await context.SaveChangesAsync(cancellationToken);

        // 5. Meters: 1 per customer + extra meter for customer 1, 5, 9 (60 total)
        var meters = new List<Meter>();
        foreach (var (user, customerNo, zoneName) in consumers)
        {
            var zoneId = user.ZoneId!.Value;
            var suffixes = (customerNo is 1 or 5 or 9) ? new[] { 1, 2 } : new[] { 1 };

            foreach (var suffix in suffixes)
            {
                meters.Add(new Meter
                {
                    OwnerUserId = user.UserId,
                    ZoneId = zoneId,
                    MeterNumber = $"MDMS-{user.UserId * 10 + suffix:D5}",
                    Address = $"House {customerNo + (zoneId * 100)}, Street {customerNo}, {zoneName}",
                    Status = (customerNo == 12 && suffix == 1) ? "Deactivated" : "Active",
                    InstalledDate = today.AddDays(-((user.UserId * 3) % 900)),
                    TariffCategory = (customerNo % 3 == 0) ? "Commercial" : "Domestic",
                    LastReading = 1000m + (user.UserId * 37)
                });
            }
        }

        context.Meters.AddRange(meters);
        await context.SaveChangesAsync(cancellationToken);

        // 6. Twelve monthly bills per customer: Nov 2025 through Oct 2026 (576 total)
        var baseMonth = new DateOnly(2025, 11, 1);
        var bills = new List<Bill>();

        foreach (var (user, _, _) in consumers)
        {
            for (var mo = 0; mo < 12; mo++)
            {
                var billingMonth = baseMonth.AddMonths(mo);
                var statusBucket = (user.UserId + mo) % 5;
                var status = statusBucket switch
                {
                    0 or 1 or 2 => "Paid",
                    3 => "Pending",
                    _ => "Overdue"
                };

                bills.Add(new Bill
                {
                    UserId = user.UserId,
                    BillingMonth = billingMonth,
                    TotalAmount = 900m + ((user.UserId * 31 + mo * 47) % 2400),
                    DueDate = billingMonth.AddMonths(1).AddDays(14),
                    Status = status,
                    PaidOn = status == "Paid" ? billingMonth.AddMonths(1).AddDays(5) : null,
                    CreatedAt = nowUtc
                });
            }
        }

        context.Bills.AddRange(bills);
        await context.SaveChangesAsync(cancellationToken);

        // 7. One daily BillDay row for every calendar day of every bill
        var billDays = new List<BillDay>(capacity: bills.Count * 31);
        foreach (var bill in bills)
        {
            var daysInMonth = DateTime.DaysInMonth(bill.BillingMonth.Year, bill.BillingMonth.Month);
            var cumulativeReading = 1000.0m;

            for (var day = 1; day <= daysInMonth; day++)
            {
                var consumption = 4.0m + ((bill.UserId * 7 + bill.BillingMonth.Month * 3 + day) % 120) / 10.0m;
                cumulativeReading += consumption;

                billDays.Add(new BillDay
                {
                    BillId = bill.BillId,
                    ReadingDate = bill.BillingMonth.AddDays(day - 1),
                    MeterReading = Math.Round(cumulativeReading, 2),
                    Consumption = Math.Round(consumption, 2),
                    Cost = Math.Round(consumption * 6.50m, 2)
                });
            }
        }

        context.BillDays.AddRange(billDays);
        await context.SaveChangesAsync(cancellationToken);

        // 8. 24 hourly readings for the first meter over one complete day
        var sampleMeter = meters.OrderBy(m => m.MeterId).First();
        var readingStart = new DateTime(2026, 11, 20, 0, 0, 0, DateTimeKind.Utc);
        var meterReadings = Enumerable.Range(0, 24).Select(hour => new MeterReading
        {
            MeterId = sampleMeter.MeterId,
            ReadingTime = readingStart.AddHours(hour),
            ReadingValue = 5000m + (hour * 0.75m),
            Consumption = 0.75m
        }).ToList();

        context.MeterReadings.AddRange(meterReadings);
        sampleMeter.LastReading = meterReadings[^1].ReadingValue;

        // 9. 24 alerts across meters and zones
        var zoneNameById = zones.ToDictionary(z => z.ZoneId, z => z.ZoneName);
        var alerts = meters.OrderBy(m => m.MeterId).Take(24).Select((meter, idx) =>
        {
            var rn = idx + 1;
            var titlePrefix = (rn % 3) switch
            {
                0 => "High consumption detected - ",
                1 => "Unusual meter reading - ",
                _ => "Meter communication issue - "
            };
            var severity = (rn % 4) switch
            {
                0 => "Critical",
                1 or 2 => "Warning",
                _ => "Info"
            };
            var status = (rn % 4) switch
            {
                0 => "Open",
                1 => "Acknowledged",
                _ => "Resolved"
            };

            return new Alert
            {
                ZoneId = meter.ZoneId,
                MeterId = meter.MeterId,
                Title = $"{titlePrefix}{zoneNameById[meter.ZoneId]}",
                Description = $"Automatically generated Phase 1 demo alert for meter {meter.MeterNumber}.",
                Severity = severity,
                Status = status,
                CreatedAt = nowUtc.AddHours(-rn * 5)
            };
        }).ToList();

        context.Alerts.AddRange(alerts);

        // 10. 20 notifications for customers
        var notifications = consumers.OrderBy(c => c.User.UserId).Take(20).Select((c, idx) =>
        {
            var rn = idx + 1;
            var (title, type) = (rn % 3) switch
            {
                0 => ("Bill payment reminder", "Payment"),
                1 => ("Monthly bill generated", "Billing"),
                _ => ("Meter reading recorded", "Meter")
            };

            return new Notification
            {
                UserId = c.User.UserId,
                Title = title,
                Message = "This is a sample notification generated for the MDMS Phase 1 demonstration.",
                Type = type,
                IsRead = rn % 2 == 0,
                CreatedAt = nowUtc.AddDays(-rn)
            };
        }).ToList();

        context.Notifications.AddRange(notifications);

        // 11. 40 audit log entries
        var allUsers = await context.Users.OrderBy(u => u.UserId).ToListAsync(cancellationToken);
        var auditLogs = Enumerable.Range(1, 40).Select(rn =>
        {
            var user = allUsers[(rn - 1) % allUsers.Count];
            var (action, resource) = (rn % 4) switch
            {
                0 => ("Viewed", "Meter"),
                1 => ("Generated", "Bill"),
                2 => ("Logged in", "Authentication"),
                _ => ("Updated profile", "User Profile")
            };

            return new AuditLog
            {
                UserId = user.UserId,
                Action = action,
                Resource = resource,
                Status = "Success",
                Timestamp = nowUtc.AddHours(-rn * 2)
            };
        }).ToList();

        context.AuditLogs.AddRange(auditLogs);

        // 12. One ZoneSetting row per zone
        var zoneSettings = zones.Select(z => new ZoneSetting
        {
            ZoneId = z.ZoneId,
            HighConsumptionThreshold = 25.00m,
            LowConsumptionThreshold = 2.00m,
            AbnormalReadingFrequency = 3,
            InactiveMeterDuration = 30,
            EmailNotifications = true,
            Smsnotifications = false
        }).ToList();

        context.ZoneSettings.AddRange(zoneSettings);

        // 13. Enterprise-wide settings
        context.EnterpriseSettings.Add(new EnterpriseSetting
        {
            DataRetentionPeriod = 365,
            AutoLogoutTimer = 15,
            AuditLogRetention = 180,
            TimeZone = "Asia/Kolkata",
            DefaultLanguage = "English",
            Currency = "INR",
            EmailNotifications = true,
            Smsnotifications = false
        });

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return true;
    }
}
