using MDMS.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

/// <summary>
/// Provider-independent development database seeder reproducing and validating the MDMS Phase 1 dataset.
/// </summary>
public static class MdmsDbSeeder
{
    private static readonly DateOnly SeedReferenceDate = new(2026, 11, 28);
    private static readonly DateOnly ReadingStartDate = new(2025, 11, 1);

    private static readonly (string Name, string Code, string Location, string Pincode, string Description)[] ZoneCatalog =
    [
        ("Mangalore", "MNG", "Mangalore Central, Dakshina Kannada", "575001", "Primary urban distribution zone covering Hampankatta, Kadri, and Bejai feeders."),
        ("Udupi", "UDP", "Udupi Town, Udupi District", "576101", "Regional distribution zone serving Manipal, Malpe, and Udupi municipal feeders."),
        ("Surathkal", "SRK", "Surathkal, Dakshina Kannada", "575014", "Coastal industrial and residential zone covering NITK, Mukka, and Baikampady."),
        ("Mulki", "MLK", "Mulki, Dakshina Kannada", "574154", "Semi-urban and agricultural feeder zone covering Mulki, Haleyangadi, and Kinnigoli.")
    ];

    private static readonly (string Name, string Email, string Phone)[] ZoneAdminCatalog =
    [
        ("Raghavendra Kamath", "raghavendra.kamath@example.com", "+91 9845010101"),
        ("Meenakshi Bhat", "meenakshi.bhat@example.com", "+91 9845020201"),
        ("Prashanth Hegde", "prashanth.hegde@example.com", "+91 9845030301"),
        ("Deepika Alva", "deepika.alva@example.com", "+91 9845040401")
    ];

    private static readonly string[][] ConsumerNamesByZone =
    [
        [
            "Ananya Shenoy", "Karthik Pai", "Nandini Rao", "Suresh Shetty",
            "Priya D'Souza", "Rohan Fernandes", "Kavitha Nayak", "Arjun Acharya",
            "Sneha Prabhu", "Manoj Salian", "Divya Kudva", "Harish Poojary"
        ],
        [
            "Aditi Upadhya", "Nikhil Ballal", "Shruti Tantri", "Vivek Hebbar",
            "Pooja Karanth", "Ganesh Holla", "Rashmi Udupa", "Sanjay Kini",
            "Bhavana Shenoy", "Tejas Maiya", "Swati Kedlaya", "Ramesh Adiga"
        ],
        [
            "Siddharth Menon", "Aishwarya Nair", "Abhishek Deshmukh", "Rekha Joshi",
            "Varun Iyer", "Lakshmi Subramanian", "Gaurav Sharma", "Pallavi Verma",
            "Tarun Malhotra", "Neha Kapoor", "Kiran Reddy", "Madhavi Chowdary"
        ],
        [
            "Naveen Bangera", "Shilpa Suvarna", "Chetan Kotian", "Vinayak Karkera",
            "Archana Amin", "Praveen Kulal", "Soumya Sanil", "Mahesh Mendon",
            "Chitra Puthran", "Rajesh Moolya", "Vidya Devadiga", "Ashok Serigar"
        ]
    ];

    private static readonly string[][] StreetsByZone =
    [
        ["Bejai Church Road", "Kadri Temple Road", "Balmatta Lane", "Hampankatta Cross", "Kankanady Bypass", "Falnir Main Road"],
        ["Car Street", "End Point Road, Manipal", "Diana Circle", "Kalsanka Road", "Shiribeedu Lane", "Malpe Harbour Road"],
        ["NITK Main Road", "Hosabettu Beach Road", "Kana Cross", "Chokkabettu Road", "Mukka Junction", "Baikampady Industrial Estate"],
        ["Bappanadu Temple Road", "Kinnigoli Main Road", "Karnad Bypass", "Kolnad Lane", "Haleyangadi Cross", "Padubidri Link Road"]
    ];

    private static readonly string[] ResidentialBuildings =
    [
        "Greenview Residency", "Shanthi Nilaya", "Cauvery Enclave", "Nethravati Heights", "Swarna Apartments", "Surya Nest"
    ];

    private static readonly string[] CommercialComplexes =
    [
        "Sapphire Arcade", "Coastal Trade Centre", "Pragati Business Park", "Vijaya Plaza"
    ];

    public static async Task<bool> SeedAsync(MdmsDbContext context, CancellationToken cancellationToken = default)
    {
        var alreadySeeded = await context.Users
            .AnyAsync(u => u.Email.EndsWith("@example.com"), cancellationToken);

        if (alreadySeeded)
        {
            return await BackfillMissingDatasetsAsync(context, cancellationToken);
        }

        var nowUtc = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // 1. Zones (4 minimum)
        var zones = ZoneCatalog.Select(z => new Zone
        {
            ZoneName = z.Name,
            Location = z.Location,
            Pincode = z.Pincode,
            Description = z.Description,
            Status = "Active",
            CreatedAt = nowUtc
        }).ToList();

        context.Zones.AddRange(zones);
        await context.SaveChangesAsync(cancellationToken);

        // 2. One ZoneAdmin and 12 Consumers per zone (48 consumers + 4 zone admins)
        var zoneAdmins = new Dictionary<int, User>();
        var consumers = new List<(User User, int CustomerNo, int ZoneIndex, string ZoneName)>();

        for (var i = 0; i < zones.Count; i++)
        {
            var zone = zones[i];
            var adminInfo = ZoneAdminCatalog[i];

            var admin = new User
            {
                ZoneId = zone.ZoneId,
                FullName = adminInfo.Name,
                Email = adminInfo.Email,
                Phone = adminInfo.Phone,
                Role = "ZoneAdmin",
                Status = "Active",
                CreatedAt = nowUtc
            };
            context.Users.Add(admin);
            zoneAdmins[zone.ZoneId] = admin;

            for (var c = 1; c <= 12; c++)
            {
                var fullName = ConsumerNamesByZone[i][c - 1];
                var status = (c == 12 && (i == 1 || i == 3))
                    ? "Deactivated"
                    : (c == 11 && i == 2)
                        ? "Pending"
                        : "Active";

                var consumer = new User
                {
                    ZoneId = zone.ZoneId,
                    FullName = fullName,
                    Email = BuildSyntheticEmail(fullName),
                    Phone = $"+91 9845{(i + 1) * 10000 + c * 17:D6}",
                    Role = "Consumer",
                    Status = status,
                    CreatedAt = nowUtc
                };
                context.Users.Add(consumer);
                consumers.Add((consumer, c, i, zone.ZoneName));
            }
        }

        // 3. Enterprise Admin (not assigned to a single zone)
        var enterpriseAdmin = new User
        {
            ZoneId = null,
            FullName = "Vikramaditya Kulkarni",
            Email = "vikram.kulkarni@example.com",
            Phone = "+91 9845001099",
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

        // 4b. UserNotificationPreferences & UserStatusHistories for all 53 users
        var allUsers = await context.Users.OrderBy(u => u.UserId).ToListAsync(cancellationToken);
        context.UserNotificationPreferences.AddRange(BuildNotificationPreferences(allUsers, nowUtc));
        context.UserStatusHistories.AddRange(BuildStatusHistories(allUsers));
        await context.SaveChangesAsync(cancellationToken);

        // 5. Meters: 1 per customer + extra meter for customer 1, 5, 9 (60 total)
        var meters = new List<Meter>();
        foreach (var (user, customerNo, zoneIdx, zoneName) in consumers)
        {
            var zoneId = user.ZoneId!.Value;
            var zoneCode = ZoneCatalog[zoneIdx].Code;
            var streets = StreetsByZone[zoneIdx];
            var suffixes = (customerNo is 1 or 5 or 9) ? new[] { 1, 2 } : new[] { 1 };

            foreach (var suffix in suffixes)
            {
                var isCommercial = customerNo % 3 == 0 || (suffix == 2 && customerNo == 5);
                var street = streets[(customerNo + suffix - 2) % streets.Length];
                var address = isCommercial
                    ? $"Shop {(customerNo * 3) + suffix}, {CommercialComplexes[(customerNo + zoneIdx) % CommercialComplexes.Length]}, {street}, {zoneName}"
                    : $"Flat {(suffix * 100) + customerNo + 1}, {ResidentialBuildings[(customerNo + zoneIdx) % ResidentialBuildings.Length]}, {street}, {zoneName}";

                meters.Add(new Meter
                {
                    OwnerUserId = user.UserId,
                    ZoneId = zoneId,
                    MeterNumber = $"KA-{zoneCode}-{user.UserId * 10 + suffix:D4}",
                    Address = address,
                    Status = (customerNo == 12 && suffix == 1) ? "Deactivated" : "Active",
                    InstalledDate = today.AddDays(-((user.UserId * 3) % 900)),
                    TariffCategory = isCommercial ? "Commercial" : "Domestic",
                    LastReading = 1000m + (user.UserId * 37)
                });
            }
        }

        context.Meters.AddRange(meters);
        await context.SaveChangesAsync(cancellationToken);

        // 6 & 7. Twelve monthly bills per customer (576 total) with reconciled BillDays
        var baseMonth = new DateOnly(2025, 11, 1);
        var bills = new List<Bill>(capacity: consumers.Count * 12);
        var pendingBillDays = new List<(Bill Bill, BillDay Day)>(capacity: consumers.Count * 366);

        foreach (var (user, customerNo, _, _) in consumers)
        {
            var rate = (customerNo % 3 == 0) ? 8.50m : 6.50m;
            var cumulativeReading = 1000.0m + (user.UserId * 25m);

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

                var daysInMonth = DateTime.DaysInMonth(billingMonth.Year, billingMonth.Month);
                var monthDays = new List<BillDay>(capacity: daysInMonth);
                var monthCostTotal = 0m;

                for (var day = 1; day <= daysInMonth; day++)
                {
                    var consumption = Math.Round(4.0m + ((user.UserId * 7 + billingMonth.Month * 3 + day) % 120) / 10.0m, 2);
                    cumulativeReading += consumption;
                    var cost = Math.Round(consumption * rate, 2);
                    monthCostTotal += cost;

                    monthDays.Add(new BillDay
                    {
                        ReadingDate = billingMonth.AddDays(day - 1),
                        MeterReading = Math.Round(cumulativeReading, 2),
                        Consumption = consumption,
                        Cost = cost
                    });
                }

                var bill = new Bill
                {
                    UserId = user.UserId,
                    BillingMonth = billingMonth,
                    TotalAmount = Math.Round(monthCostTotal, 2),
                    DueDate = billingMonth.AddMonths(1).AddDays(14),
                    Status = status,
                    PaidOn = status == "Paid" ? billingMonth.AddMonths(1).AddDays(5) : null,
                    CreatedAt = nowUtc
                };

                bills.Add(bill);
                foreach (var bd in monthDays)
                {
                    pendingBillDays.Add((bill, bd));
                }
            }
        }

        context.Bills.AddRange(bills);
        await context.SaveChangesAsync(cancellationToken);

        foreach (var (bill, day) in pendingBillDays)
        {
            day.BillId = bill.BillId;
        }
        context.BillDays.AddRange(pendingBillDays.Select(x => x.Day));
        await context.SaveChangesAsync(cancellationToken);

        // 8. MeterReadings: 393 days across all 60 meters + 7 days of hourly readings for 12 demo meters
        var meterReadings = BuildMeterReadings(meters, existingKeys: null, out var latestByMeter);
        context.MeterReadings.AddRange(meterReadings);
        foreach (var meter in meters)
        {
            if (latestByMeter.TryGetValue(meter.MeterId, out var latest))
            {
                meter.LastReading = latest;
            }
        }

        // 9. 24 realistic alerts distributed evenly across all 4 zones (6 per zone)
        var zoneNameById = zones.ToDictionary(z => z.ZoneId, z => z.ZoneName);
        var alertMeters = meters
            .GroupBy(m => m.ZoneId)
            .OrderBy(g => g.Key)
            .SelectMany(g => g.OrderBy(m => m.MeterId).Take(6))
            .ToList();

        var alerts = alertMeters.Select((meter, idx) =>
        {
            var rn = idx + 1;
            var zoneName = zoneNameById[meter.ZoneId];
            var (title, description, severity) = (rn % 4) switch
            {
                0 => (
                    $"Sustained peak load exceeded — {zoneName}",
                    $"Meter {meter.MeterNumber} recorded 28.40 kWh in 24 hours, exceeding the 25.00 kWh {zoneName} zone threshold.",
                    "Critical"
                ),
                1 => (
                    $"AMI telemetry timeout — {zoneName}",
                    $"No automated interval packet received from meter {meter.MeterNumber} for 12 consecutive hours.",
                    "Warning"
                ),
                2 => (
                    $"Irregular interval spike — {zoneName}",
                    $"Abrupt evening load jump observed on {meter.TariffCategory?.ToLowerInvariant() ?? "domestic"} meter {meter.MeterNumber}.",
                    "Warning"
                ),
                _ => (
                    $"Scheduled firmware sync completed — {zoneName}",
                    $"Meter {meter.MeterNumber} completed routine time-of-use tariff sync with zero packet loss.",
                    "Info"
                )
            };

            var status = (rn % 3) switch
            {
                0 => "Open",
                1 => "Acknowledged",
                _ => "Resolved"
            };

            return new Alert
            {
                ZoneId = meter.ZoneId,
                MeterId = meter.MeterId,
                Title = title,
                Description = description,
                Severity = severity,
                Status = status,
                CreatedAt = nowUtc.AddHours(-rn * 5)
            };
        }).ToList();

        context.Alerts.AddRange(alerts);

        // 10. 24 realistic notifications: 4 varied for default demo consumer + 20 across all zones
        var defaultConsumer = consumers.First(c => c.ZoneIndex == 0 && c.CustomerNo == 1).User;
        var notifications = new List<Notification>
        {
            new()
            {
                UserId = defaultConsumer.UserId,
                Title = "October 2026 electricity bill ready",
                Message = "Your monthly bill for October 2026 has been generated. Review your daily usage breakdown under Bills & Payments.",
                Type = "Billing",
                IsRead = false,
                CreatedAt = nowUtc.AddDays(-1)
            },
            new()
            {
                UserId = defaultConsumer.UserId,
                Title = "Upcoming payment due reminder",
                Message = "Your pending electricity invoice is due on 15 Nov 2026. Pay before the due date to avoid late surcharge.",
                Type = "Payment",
                IsRead = false,
                CreatedAt = nowUtc.AddDays(-3)
            },
            new()
            {
                UserId = defaultConsumer.UserId,
                Title = "Above-average daily consumption",
                Message = "Your primary meter recorded 18% higher consumption yesterday compared to your 7-day rolling baseline.",
                Type = "HighConsumption",
                IsRead = true,
                CreatedAt = nowUtc.AddDays(-6)
            },
            new()
            {
                UserId = defaultConsumer.UserId,
                Title = "Scheduled feeder maintenance",
                Message = "Routine substation inspection is scheduled in Mangalore Central on Sunday between 06:00 and 08:00 IST.",
                Type = "Maintenance",
                IsRead = true,
                CreatedAt = nowUtc.AddDays(-10)
            }
        };

        var otherConsumers = consumers
            .Where(c => c.User.UserId != defaultConsumer.UserId)
            .OrderBy(c => c.CustomerNo)
            .ThenBy(c => c.ZoneIndex)
            .Take(20)
            .ToList();

        for (var idx = 0; idx < otherConsumers.Count; idx++)
        {
            var rn = idx + 1;
            var consumerZone = otherConsumers[idx].ZoneName;
            var (title, message, type) = (rn % 4) switch
            {
                0 => (
                    "Payment due reminder",
                    $"Your recent {consumerZone} electricity invoice is approaching its due date.",
                    "Payment"
                ),
                1 => (
                    "Monthly bill generated",
                    "Your latest monthly billing statement and daily consumption summary are now available.",
                    "Billing"
                ),
                2 => (
                    "High consumption threshold notice",
                    $"Daily usage on your {consumerZone} connection exceeded your recent weekly average.",
                    "HighConsumption"
                ),
                _ => (
                    "Planned feeder maintenance",
                    $"Scheduled line maintenance in {consumerZone} zone may cause brief telemetry delays.",
                    "Maintenance"
                )
            };

            notifications.Add(new Notification
            {
                UserId = otherConsumers[idx].User.UserId,
                Title = title,
                Message = message,
                Type = type,
                IsRead = rn % 2 == 0,
                CreatedAt = nowUtc.AddDays(-rn)
            });
        }

        context.Notifications.AddRange(notifications);

        // 11. 40 meaningful audit log entries with varied actions, resources, and statuses
        var auditTemplates = new (string Action, string Resource, string Status)[]
        {
            ("Viewed meter telemetry", "Meter/KA-MNG-0021", "Success"),
            ("Generated monthly billing batch", "Bills/2026-10", "Success"),
            ("Signed into MDMS portal", "Auth/Session", "Success"),
            ("Updated notification preferences", "User/NotificationPreferences", "Success"),
            ("Reviewed zone consumption report", "Report/Mangalore", "Success"),
            ("Acknowledged peak load alert", "Alert/Udupi", "Success"),
            ("Inspected consumer account", "User/ConsumerProfile", "Success"),
            ("Invalid credential attempt", "Auth/Login", "Failed"),
            ("Cross-zone meter edit blocked", "Meter/KA-UDP-0151", "Denied"),
            ("Threshold configuration warning", "ZoneSettings/Surathkal", "Warning")
        };

        var auditLogs = Enumerable.Range(1, 40).Select(rn =>
        {
            var user = allUsers[(rn - 1) % allUsers.Count];
            var template = auditTemplates[(rn - 1) % auditTemplates.Length];

            return new AuditLog
            {
                UserId = user.UserId,
                Action = template.Action,
                Resource = template.Resource,
                Status = template.Status,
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

    private static string BuildSyntheticEmail(string fullName)
    {
        var parts = fullName
            .Replace("'", string.Empty)
            .ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return $"{string.Join('.', parts)}@example.com";
    }

    private static async Task<bool> BackfillMissingDatasetsAsync(MdmsDbContext context, CancellationToken cancellationToken)
    {
        var nowUtc = DateTime.UtcNow;
        var changed = false;

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        var users = await context.Users.OrderBy(u => u.UserId).ToListAsync(cancellationToken);

        var existingPrefUserIds = await context.UserNotificationPreferences
            .Select(p => p.UserId)
            .ToHashSetAsync(cancellationToken);
        var missingPrefs = BuildNotificationPreferences(
            users.Where(u => !existingPrefUserIds.Contains(u.UserId)),
            nowUtc);

        if (missingPrefs.Count > 0)
        {
            context.UserNotificationPreferences.AddRange(missingPrefs);
            changed = true;
        }

        var existingHistoryUserIds = await context.UserStatusHistories
            .Select(h => h.UserId)
            .Distinct()
            .ToHashSetAsync(cancellationToken);
        var missingHistories = BuildStatusHistories(
            users.Where(u => !existingHistoryUserIds.Contains(u.UserId)));

        if (missingHistories.Count > 0)
        {
            context.UserStatusHistories.AddRange(missingHistories);
            changed = true;
        }

        var meters = await context.Meters.OrderBy(m => m.MeterId).ToListAsync(cancellationToken);
        var existingReadingKeys = (await context.MeterReadings
            .Select(r => new { r.MeterId, r.ReadingTime })
            .ToListAsync(cancellationToken))
            .Select(r => (r.MeterId, r.ReadingTime))
            .ToHashSet();

        var missingReadings = BuildMeterReadings(meters, existingReadingKeys, out _);
        if (missingReadings.Count > 0)
        {
            context.MeterReadings.AddRange(missingReadings);
            changed = true;
        }

        if (!changed)
        {
            await transaction.RollbackAsync(cancellationToken);
            return false;
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private static List<UserNotificationPreference> BuildNotificationPreferences(IEnumerable<User> users, DateTime nowUtc) =>
        users.Select(u => new UserNotificationPreference
        {
            UserId = u.UserId,
            EmailNotifications = true,
            Smsnotifications = u.UserId % 2 == 1,
            UpdatedAt = nowUtc
        }).ToList();

    private static List<UserStatusHistory> BuildStatusHistories(IEnumerable<User> users)
    {
        var histories = new List<UserStatusHistory>();
        foreach (var user in users)
        {
            var joinDate = (user.UserId % 3 == 0)
                ? new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)
                : new DateTime(2024, 1, 15, 0, 0, 0, DateTimeKind.Utc);

            if (string.Equals(user.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
            {
                var deactivatedAt = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
                histories.Add(new UserStatusHistory
                {
                    UserId = user.UserId,
                    Status = "Active",
                    EffectiveFrom = joinDate,
                    EffectiveTo = deactivatedAt,
                    Notes = "Initial active account period"
                });
                histories.Add(new UserStatusHistory
                {
                    UserId = user.UserId,
                    Status = "Deactivated",
                    EffectiveFrom = deactivatedAt,
                    EffectiveTo = null,
                    Notes = "Account deactivated in 2026"
                });
            }
            else if (string.Equals(user.Status, "Pending", StringComparison.OrdinalIgnoreCase))
            {
                histories.Add(new UserStatusHistory
                {
                    UserId = user.UserId,
                    Status = "Pending",
                    EffectiveFrom = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                    EffectiveTo = null,
                    Notes = "Pending meter commissioning"
                });
            }
            else if (user.Role == "Consumer" && user.UserId % 13 == 0)
            {
                var suspendedAt = new DateTime(2025, 5, 1, 0, 0, 0, DateTimeKind.Utc);
                var reactivatedAt = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc);
                histories.Add(new UserStatusHistory
                {
                    UserId = user.UserId,
                    Status = "Active",
                    EffectiveFrom = joinDate,
                    EffectiveTo = suspendedAt,
                    Notes = "Initial active account period"
                });
                histories.Add(new UserStatusHistory
                {
                    UserId = user.UserId,
                    Status = "Deactivated",
                    EffectiveFrom = suspendedAt,
                    EffectiveTo = reactivatedAt,
                    Notes = "Temporary disconnection during 2025"
                });
                histories.Add(new UserStatusHistory
                {
                    UserId = user.UserId,
                    Status = "Active",
                    EffectiveFrom = reactivatedAt,
                    EffectiveTo = null,
                    Notes = "Reconnected in 2026"
                });
            }
            else
            {
                histories.Add(new UserStatusHistory
                {
                    UserId = user.UserId,
                    Status = "Active",
                    EffectiveFrom = joinDate,
                    EffectiveTo = null,
                    Notes = "Active consumer/admin account"
                });
            }
        }

        return histories;
    }

    private static List<MeterReading> BuildMeterReadings(
        List<Meter> meters,
        HashSet<(int MeterId, DateTime ReadingTime)>? existingKeys,
        out Dictionary<int, decimal> latestByMeter)
    {
        var readings = new List<MeterReading>();
        latestByMeter = new Dictionary<int, decimal>(meters.Count);

        var hourlyMeterIds = meters
            .GroupBy(m => m.ZoneId)
            .SelectMany(g => g.OrderBy(m => m.MeterId).Take(3))
            .Select(m => m.MeterId)
            .ToHashSet();

        var hourlyWindowStart = SeedReferenceDate.AddDays(-6);

        foreach (var meter in meters.OrderBy(m => m.MeterId))
        {
            var cumulative = 1000.0m + (meter.MeterId * 25m);
            var isHourlyMeter = hourlyMeterIds.Contains(meter.MeterId);

            for (var date = ReadingStartDate; date <= SeedReferenceDate; date = date.AddDays(1))
            {
                var dailyBase = 4.5m + ((meter.MeterId * 5 + date.Month * 3 + date.Day) % 110) / 10.0m;

                if (isHourlyMeter && date >= hourlyWindowStart)
                {
                    for (var hour = 0; hour < 24; hour++)
                    {
                        var ts = new DateTime(date.Year, date.Month, date.Day, hour, 0, 0, DateTimeKind.Utc);
                        var weight = hour is >= 18 and <= 21 ? 1.45m : hour is >= 0 and <= 5 ? 0.55m : 1.00m;
                        var hourlyConsumption = Math.Round((dailyBase / 24.0m) * weight, 2);
                        cumulative += hourlyConsumption;

                        if (existingKeys is null || !existingKeys.Contains((meter.MeterId, ts)))
                        {
                            readings.Add(new MeterReading
                            {
                                MeterId = meter.MeterId,
                                ReadingTime = ts,
                                ReadingValue = Math.Round(cumulative, 2),
                                Consumption = hourlyConsumption,
                                Source = "SmartMeter",
                                Notes = hour == 19
                                    ? "Peak evening tariff window (18:00–22:00)"
                                    : hour == 3
                                        ? "Off-peak overnight baseline"
                                        : null
                            });
                        }
                    }
                }
                else
                {
                    var ts = new DateTime(date.Year, date.Month, date.Day, 23, 59, 0, DateTimeKind.Utc);
                    var dailyConsumption = Math.Round(dailyBase, 2);
                    cumulative += dailyConsumption;

                    if (existingKeys is null || !existingKeys.Contains((meter.MeterId, ts)))
                    {
                        var isManual = date.Day % 10 == 0;
                        var isEstimated = !isManual && date.Day == 28 && meter.MeterId % 7 == 0;
                        readings.Add(new MeterReading
                        {
                            MeterId = meter.MeterId,
                            ReadingTime = ts,
                            ReadingValue = Math.Round(cumulative, 2),
                            Consumption = dailyConsumption,
                            Source = isManual ? "Manual" : isEstimated ? "Estimated" : "SmartMeter",
                            Notes = isManual
                                ? "Field technician visual verification"
                                : isEstimated
                                    ? "Estimated from 7-day rolling average"
                                    : date.Day % 15 == 0
                                        ? "Scheduled AMI daily rollup"
                                        : null
                        });
                    }
                }
            }

            latestByMeter[meter.MeterId] = Math.Round(cumulative, 2);
        }

        return readings;
    }
}
