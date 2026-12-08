using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Persistence;

/// <summary>
/// Provider-independent development database seeder reproducing and validating the MDMS dataset with ASP.NET Core Identity.
/// </summary>
public static class MdmsDbSeeder
{
    private static readonly DateOnly SeedReferenceDate = new(2026, 11, 28);
    private static readonly DateOnly ReadingStartDate = new(2025, 11, 1);
    private static readonly DateOnly HourlyWindowStartDate = SeedReferenceDate.AddDays(-119); // 120 days (~4 months)

    private static readonly (string Name, string Code, string Location, string Pincode, string Description, decimal Latitude, decimal Longitude)[] ZoneCatalog =
    [
        ("Mangalore", "MNG", "Mangalore Central, Dakshina Kannada", "575001", "Primary urban distribution zone covering Hampankatta, Kadri, and Bejai feeders.", 12.914100m, 74.856000m),
        ("Udupi", "UDP", "Udupi Town, Udupi District", "576101", "Regional distribution zone serving Manipal, Malpe, and Udupi municipal feeders.", 13.340900m, 74.742100m),
        ("Surathkal", "SRK", "Surathkal, Dakshina Kannada", "575014", "Coastal industrial and residential zone covering NITK, Mukka, and Baikampady.", 13.010800m, 74.794300m),
        ("Mulki", "MLK", "Mulki, Dakshina Kannada", "574154", "Semi-urban and agricultural feeder zone covering Mulki, Haleyangadi, and Kinnigoli.", 13.091300m, 74.792400m)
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

    public static async Task<bool> SeedAsync(
        MdmsDbContext context,
        UserManager<User> userManager,
        SingleRoleAssignmentService roleService,
        string? developmentPassword,
        CancellationToken cancellationToken = default)
    {
        await roleService.EnsureRolesExistAsync(cancellationToken);

        var alreadySeeded = await context.Users
            .AnyAsync(u => u.Email != null && u.Email.EndsWith("@example.com"), cancellationToken);

        if (alreadySeeded)
        {
            return await BackfillMissingDatasetsAsync(context, userManager, roleService, developmentPassword, cancellationToken);
        }

        if (string.IsNullOrWhiteSpace(developmentPassword))
        {
            throw new InvalidOperationException(
                "Development seed password is not configured. Configure 'Seed:DefaultPassword' via .NET User Secrets or the Seed__DefaultPassword environment variable.");
        }

        var nowUtc = DateTime.UtcNow;
        var today = DateOnly.FromDateTime(nowUtc);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // 1. Zones (4 minimum) with coordinates
        var zones = ZoneCatalog.Select(z => new Zone
        {
            ZoneName = z.Name,
            Location = z.Location,
            Pincode = z.Pincode,
            Description = z.Description,
            Latitude = z.Latitude,
            Longitude = z.Longitude,
            Status = "Active",
            CreatedAt = nowUtc
        }).ToList();

        context.Zones.AddRange(zones);
        await context.SaveChangesAsync(cancellationToken);

        // 2. One ZoneAdmin and 12 Consumers per zone (48 consumers + 4 zone admins)
        var zoneAdmins = new Dictionary<int, User>();
        var consumers = new List<(User User, int CustomerNo, int ZoneIndex, string ZoneName)>();
        var userRolesById = new Dictionary<int, string>();

        static async Task CreateSeedUserAsync(
            UserManager<User> userManager,
            SingleRoleAssignmentService roleService,
            User user,
            string role,
            string password,
            Dictionary<int, string> roleMap,
            CancellationToken ct)
        {
            var createResult = await userManager.CreateAsync(user, password);
            if (!createResult.Succeeded)
            {
                var errors = string.Join("; ", createResult.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"Failed to create seeded user '{user.Email}': {errors}");
            }

            var roleResult = await roleService.SetSingleRoleAsync(user, role, ct);
            if (!roleResult.Succeeded)
            {
                var errors = string.Join("; ", roleResult.Errors.Select(e => e.Description));
                throw new InvalidOperationException($"Failed to assign role '{role}' to seeded user '{user.Email}': {errors}");
            }

            roleMap[user.Id] = role;
        }

        for (var i = 0; i < zones.Count; i++)
        {
            var zone = zones[i];
            var adminInfo = ZoneAdminCatalog[i];

            var admin = new User
            {
                ZoneId = zone.ZoneId,
                FullName = adminInfo.Name,
                UserName = adminInfo.Email,
                Email = adminInfo.Email,
                EmailConfirmed = true,
                PhoneNumber = adminInfo.Phone,
                Status = "Active",
                CreatedAt = nowUtc
            };
            await CreateSeedUserAsync(userManager, roleService, admin, MdmsRoles.ZoneAdmin, developmentPassword, userRolesById, cancellationToken);
            zoneAdmins[zone.ZoneId] = admin;

            for (var c = 1; c <= 12; c++)
            {
                var fullName = ConsumerNamesByZone[i][c - 1];
                var status = (c == 12 && (i == 1 || i == 3))
                    ? "Deactivated"
                    : (c == 11 && i == 2)
                        ? "Pending"
                        : "Active";

                var consumerEmail = BuildSyntheticEmail(fullName);
                var consumer = new User
                {
                    ZoneId = zone.ZoneId,
                    FullName = fullName,
                    UserName = consumerEmail,
                    Email = consumerEmail,
                    EmailConfirmed = status != "Pending",
                    PhoneNumber = $"+91 9845{(i + 1) * 10000 + c * 17:D6}",
                    Status = status,
                    CreatedAt = nowUtc,
                    DeactivatedAt = status == "Deactivated" ? new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc) : null,
                    DeactivationReason = status == "Deactivated" ? "Account deactivated in 2026" : null
                };
                await CreateSeedUserAsync(userManager, roleService, consumer, MdmsRoles.Consumer, developmentPassword, userRolesById, cancellationToken);
                consumers.Add((consumer, c, i, zone.ZoneName));
            }
        }

        // 3. Enterprise Admin (not assigned to a single zone)
        var enterpriseAdmin = new User
        {
            ZoneId = null,
            FullName = "Vikramaditya Kulkarni",
            UserName = "vikram.kulkarni@example.com",
            Email = "vikram.kulkarni@example.com",
            EmailConfirmed = true,
            PhoneNumber = "+91 9845001099",
            Status = "Active",
            CreatedAt = nowUtc
        };
        await CreateSeedUserAsync(userManager, roleService, enterpriseAdmin, MdmsRoles.EnterpriseAdmin, developmentPassword, userRolesById, cancellationToken);

        // 4. Link each zone to its admin
        foreach (var zone in zones)
        {
            zone.AdminUserId = zoneAdmins[zone.ZoneId].Id;
        }
        await context.SaveChangesAsync(cancellationToken);

        // 4b. UserNotificationPreferences & UserStatusHistories for all 53 users
        var allUsers = await context.Users.OrderBy(u => u.Id).ToListAsync(cancellationToken);
        context.UserNotificationPreferences.AddRange(BuildNotificationPreferences(allUsers, nowUtc));
        context.UserStatusHistories.AddRange(BuildStatusHistories(allUsers, userRolesById));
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
                    OwnerUserId = user.Id,
                    ZoneId = zoneId,
                    MeterNumber = $"KA-{zoneCode}-{user.Id * 10 + suffix:D4}",
                    Address = address,
                    Status = (customerNo == 12 && suffix == 1) ? "Deactivated" : "Active",
                    InstalledDate = today.AddDays(-((user.Id * 3) % 900)),
                    TariffCategory = isCommercial ? "Commercial" : "Domestic",
                    LastReading = 1000m + (user.Id * 37)
                });
            }
        }

        AssignMissingMeterCoordinates(zones, meters);

        context.Meters.AddRange(meters);
        await context.SaveChangesAsync(cancellationToken);

        // 6. MeterReadings: 393 days across all 60 meters + 120 days of hourly readings for 12 demo meters
        var zoneNameById = zones.ToDictionary(z => z.ZoneId, z => z.ZoneName);
        var meterReadings = BuildMeterReadings(meters, zoneNameById, existingKeys: null, out var latestByMeter);
        context.MeterReadings.AddRange(meterReadings);
        foreach (var meter in meters)
        {
            if (latestByMeter.TryGetValue(meter.MeterId, out var latest))
            {
                meter.LastReading = latest;
            }
        }

        // 7 & 8. Twelve monthly meter-level bills per meter (720 total) with reconciled BillDays & Mock PaymentTransactions
        var (bills, pendingBillDays) = BuildSeedMeterBillsAndDays(meters, meterReadings, nowUtc);
        context.Bills.AddRange(bills);
        await context.SaveChangesAsync(cancellationToken);

        foreach (var (bill, day) in pendingBillDays)
        {
            day.BillId = bill.BillId;
        }
        context.BillDays.AddRange(pendingBillDays.Select(x => x.Day));
        await context.SaveChangesAsync(cancellationToken);

        var seedPayments = BuildSeedMockPayments(bills, nowUtc);
        context.PaymentTransactions.AddRange(seedPayments);
        await context.SaveChangesAsync(cancellationToken);

        // 9. 24 realistic alerts distributed evenly across all 4 zones (6 per zone)
        var alertMeters = meters
            .GroupBy(m => m.ZoneId)
            .OrderBy(g => g.Key)
            .SelectMany(g => g.OrderBy(m => m.MeterId).Take(6))
            .ToList();

        var alerts = alertMeters.Select((meter, idx) =>
        {
            var rn = idx + 1;
            var zoneName = zoneNameById[meter.ZoneId];
            var (ruleType, title, description, severity, observed, threshold) = (rn % 4) switch
            {
                0 => (
                    "HighConsumption",
                    $"Sustained peak load exceeded — {zoneName}",
                    $"Meter {meter.MeterNumber} recorded 28.40 kWh in 24 hours, exceeding the 25.00 kWh {zoneName} zone threshold.",
                    "Critical",
                    28.40m,
                    25.00m
                ),
                1 => (
                    "InactiveMeter",
                    $"AMI telemetry timeout — {zoneName}",
                    $"No automated interval packet received from meter {meter.MeterNumber} for 32 consecutive days.",
                    "Warning",
                    32.00m,
                    30.00m
                ),
                2 => (
                    "AbnormalFrequency",
                    $"Irregular interval spike — {zoneName}",
                    $"Observed reading cadence exceeded 3.5x expected frequency on {meter.TariffCategory?.ToLowerInvariant() ?? "domestic"} meter {meter.MeterNumber}.",
                    "Warning",
                    3.50m,
                    3.00m
                ),
                _ => (
                    "Manual",
                    $"Scheduled firmware sync completed — {zoneName}",
                    $"Meter {meter.MeterNumber} completed routine time-of-use tariff sync with zero packet loss.",
                    "Info",
                    (decimal?)null,
                    (decimal?)null
                )
            };

            var status = (rn % 3) switch
            {
                0 => "Open",
                1 => "Acknowledged",
                _ => "Resolved"
            };
            var createdAt = nowUtc.AddHours(-rn * 5);

            return new Alert
            {
                ZoneId = meter.ZoneId,
                MeterId = meter.MeterId,
                Title = title,
                Description = description,
                Severity = severity,
                Status = status,
                RuleType = ruleType,
                ObservedValue = observed,
                ThresholdValue = threshold,
                EvaluationWindowStartUtc = createdAt.AddHours(-24),
                EvaluationWindowEndUtc = createdAt,
                AcknowledgedAtUtc = status is "Acknowledged" or "Resolved" ? createdAt.AddHours(1) : null,
                ResolvedAtUtc = status == "Resolved" ? createdAt.AddHours(2) : null,
                ResolutionNote = status == "Resolved" ? "Seeded baseline alert resolved." : null,
                CreatedAt = createdAt
            };
        }).ToList();

        context.Alerts.AddRange(alerts);

        // 10. 24 realistic notifications: 4 varied for default demo consumer + 20 across all zones
        var defaultConsumer = consumers.First(c => c.ZoneIndex == 0 && c.CustomerNo == 1).User;
        var notifications = new List<Notification>
        {
            new()
            {
                UserId = defaultConsumer.Id,
                Title = "October 2026 electricity bill ready",
                Message = "Your monthly bill for October 2026 has been generated. Review your daily usage breakdown under Bills & Payments.",
                Type = "Billing",
                IsRead = false,
                CreatedAt = nowUtc.AddDays(-1)
            },
            new()
            {
                UserId = defaultConsumer.Id,
                Title = "Upcoming payment due reminder",
                Message = "Your pending electricity invoice is due on 15 Nov 2026. Pay before the due date to avoid late surcharge.",
                Type = "Payment",
                IsRead = false,
                CreatedAt = nowUtc.AddDays(-3)
            },
            new()
            {
                UserId = defaultConsumer.Id,
                Title = "Above-average daily consumption",
                Message = "Your primary meter recorded 18% higher consumption yesterday compared to your 7-day rolling baseline.",
                Type = "HighConsumption",
                IsRead = true,
                CreatedAt = nowUtc.AddDays(-6)
            },
            new()
            {
                UserId = defaultConsumer.Id,
                Title = "Scheduled feeder maintenance",
                Message = "Routine substation inspection is scheduled in Mangalore Central on Sunday between 06:00 and 08:00 IST.",
                Type = "Maintenance",
                IsRead = true,
                CreatedAt = nowUtc.AddDays(-10)
            }
        };

        var otherConsumers = consumers
            .Where(c => c.User.Id != defaultConsumer.Id)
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
                UserId = otherConsumers[idx].User.Id,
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
                UserId = user.Id,
                Action = template.Action,
                Resource = template.Resource,
                Status = template.Status,
                Timestamp = nowUtc.AddHours(-rn * 2)
            };
        }).ToList();

        context.AuditLogs.AddRange(auditLogs);

        // 12. One ZoneSetting row per zone
        var zoneSettings = zones.Select(z => ZoneSettingDefaults.CreateDefault(z.ZoneId)).ToList();

        context.ZoneSettings.AddRange(zoneSettings);

        // 13. Enterprise-wide settings & default role permissions matrix
        context.EnterpriseSettings.Add(new EnterpriseSetting
        {
            DataRetentionPeriod = 365,
            AutoLogoutTimer = 15,
            AuditLogRetention = 180,
            TimeZone = "Asia/Kolkata",
            DefaultLanguage = "English",
            Currency = "INR",
            EmailNotifications = true,
            Smsnotifications = false,
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            DateFormat = "dd/MM/yyyy"
        });

        context.RolePermissions.AddRange(RolePermissionDefaults.CreateAll(nowUtc));

        await context.SaveChangesAsync(cancellationToken);

        var seedDeliveries = notifications.Select(n => new NotificationDelivery
        {
            NotificationId = n.NotificationId,
            EventId = $"seed-notif-{n.NotificationId}",
            RecipientUserId = n.UserId,
            NotificationType = n.Type ?? "Billing",
            Channel = "InApp",
            Status = "Simulated",
            AttemptCount = 1,
            LastAttemptAtUtc = n.CreatedAt ?? nowUtc,
            ProviderAcceptedAtUtc = n.CreatedAt ?? nowUtc,
            CreatedAtUtc = n.CreatedAt ?? nowUtc
        }).ToList();
        context.NotificationDeliveries.AddRange(seedDeliveries);
        await context.SaveChangesAsync(cancellationToken);

        await transaction.CommitAsync(cancellationToken);

        return true;
    }

    private static (List<Bill> Bills, List<(Bill Bill, BillDay Day)> PendingBillDays) BuildSeedMeterBillsAndDays(
        List<Meter> meters,
        List<MeterReading> readings,
        DateTime nowUtc)
    {
        var baseMonth = new DateOnly(2025, 11, 1);
        var bills = new List<Bill>(capacity: meters.Count * 12);
        var pendingBillDays = new List<(Bill Bill, BillDay Day)>(capacity: meters.Count * 366);

        var dailyReadingsByMeterDate = readings
            .GroupBy(r => (r.MeterId, DateOnly.FromDateTime(r.ReadingTime)))
            .ToDictionary(
                g => g.Key,
                g => (
                    MaxReading: g.Max(r => r.ReadingValue),
                    TotalConsumption: g.Sum(r => r.Consumption ?? 0m)));

        foreach (var meter in meters.OrderBy(m => m.MeterId))
        {
            var isFixedMode = meter.MeterId % 5 == 0;
            var tariffMode = isFixedMode ? "Fixed" : "Slab";
            var tariffSnapshot = isFixedMode
                ? """{"mode":"Fixed","fixedRatePerKwh":5.00,"lateFee":25.00}"""
                : """{"mode":"Slab","slab1Rate":3.50,"slab2Rate":4.80,"slab3Rate":6.00,"fixedCharge":50.00,"taxRate":0.05,"lateFee":25.00}""";
            var cumulativeReading = 1000.0m + (meter.MeterId * 25m);

            for (var mo = 0; mo < 12; mo++)
            {
                var billingMonth = baseMonth.AddMonths(mo);
                var periodStart = billingMonth;
                var periodEnd = billingMonth.AddMonths(1).AddDays(-1);
                var dueDate = billingMonth.AddMonths(1).AddDays(11); // Official 12th of following month

                var statusBucket = (meter.MeterId + mo) % 5;
                var status = statusBucket switch
                {
                    0 or 1 or 2 => "Paid",
                    3 => "Pending",
                    _ => "Overdue"
                };

                var daysInMonth = DateTime.DaysInMonth(billingMonth.Year, billingMonth.Month);
                var monthDays = new List<BillDay>(capacity: daysInMonth);
                var totalConsumption = 0m;

                for (var day = 1; day <= daysInMonth; day++)
                {
                    var readingDate = billingMonth.AddDays(day - 1);
                    decimal consumption;
                    decimal meterReadingValue;

                    if (dailyReadingsByMeterDate.TryGetValue((meter.MeterId, readingDate), out var dayData) && dayData.TotalConsumption > 0m)
                    {
                        consumption = dayData.TotalConsumption;
                        meterReadingValue = dayData.MaxReading;
                        cumulativeReading = meterReadingValue;
                    }
                    else
                    {
                        consumption = Math.Round(4.0m + ((meter.MeterId * 7 + billingMonth.Month * 3 + day) % 120) / 10.0m, 2);
                        cumulativeReading += consumption;
                        meterReadingValue = cumulativeReading;
                    }

                    totalConsumption += consumption;
                    monthDays.Add(new BillDay
                    {
                        ReadingDate = readingDate,
                        MeterReading = meterReadingValue,
                        Consumption = consumption,
                        Cost = 0m
                    });
                }

                decimal energyCharge;
                decimal fixedCharge;
                decimal taxAmount;

                if (isFixedMode)
                {
                    energyCharge = Math.Round(totalConsumption * 5.00m, 2);
                    fixedCharge = 0m;
                    taxAmount = 0m;
                }
                else
                {
                    var s1 = Math.Min(totalConsumption, 100m);
                    var s2 = Math.Min(Math.Max(totalConsumption - 100m, 0m), 100m);
                    var s3 = Math.Max(totalConsumption - 200m, 0m);
                    energyCharge = Math.Round(s1 * 3.50m + s2 * 4.80m + s3 * 6.00m, 2);
                    fixedCharge = 50.00m;
                    taxAmount = Math.Round((energyCharge + fixedCharge) * 0.05m, 2);
                }

                var preLateTotal = Math.Round(energyCharge + fixedCharge + taxAmount, 2);
                var lateFee = status == "Overdue" ? 25.00m : 0m;
                var totalAmount = preLateTotal + lateFee;

                // Allocate preLateTotal across BillDays proportionally so SUM(BillDays.Cost) == preLateTotal
                var allocatedSum = 0m;
                for (var i = 0; i < monthDays.Count; i++)
                {
                    if (i == monthDays.Count - 1)
                    {
                        monthDays[i].Cost = preLateTotal - allocatedSum;
                    }
                    else
                    {
                        var ratio = totalConsumption > 0m ? monthDays[i].Consumption / totalConsumption : 1m / monthDays.Count;
                        var dayCost = Math.Round(preLateTotal * ratio, 2);
                        monthDays[i].Cost = dayCost;
                        allocatedSum += dayCost;
                    }
                }

                var bill = new Bill
                {
                    MeterId = meter.MeterId,
                    UserId = meter.OwnerUserId,
                    BillingMonth = billingMonth,
                    BillingPeriodStart = periodStart,
                    BillingPeriodEnd = periodEnd,
                    TotalConsumption = totalConsumption,
                    TariffMode = tariffMode,
                    TariffSnapshotJson = tariffSnapshot,
                    EnergyCharge = energyCharge,
                    FixedCharge = fixedCharge,
                    TaxAmount = taxAmount,
                    LateFee = lateFee,
                    TotalAmount = totalAmount,
                    Currency = "INR",
                    DueDate = dueDate,
                    Status = status,
                    PaidOn = status == "Paid" ? billingMonth.AddMonths(1).AddDays(5) : null,
                    CreatedAt = nowUtc,
                    GeneratedAtUtc = nowUtc,
                    LateFeeAppliedAtUtc = lateFee > 0m ? nowUtc : null,
                    ConcurrencyStamp = Guid.NewGuid()
                };

                bills.Add(bill);
                foreach (var bd in monthDays)
                {
                    pendingBillDays.Add((bill, bd));
                }
            }
        }

        return (bills, pendingBillDays);
    }

    private static List<PaymentTransaction> BuildSeedMockPayments(List<Bill> bills, DateTime nowUtc) =>
        bills
            .Where(b => b.Status == "Paid")
            .Select(b =>
            {
                var paidAt = b.PaidOn.HasValue
                    ? new DateTime(b.PaidOn.Value.Year, b.PaidOn.Value.Month, b.PaidOn.Value.Day, 10, 0, 0, DateTimeKind.Utc)
                    : nowUtc;
                return new PaymentTransaction
                {
                    BillId = b.BillId,
                    UserId = b.UserId,
                    Provider = "Mock",
                    PaymentMethod = "Simulated",
                    Amount = b.TotalAmount,
                    AmountMinorUnits = (long)Math.Round(b.TotalAmount * 100m, 0),
                    ReservedAmount = b.TotalAmount,
                    Currency = b.Currency,
                    Status = "Succeeded",
                    IdempotencyKey = $"seed-pay-{b.BillId}",
                    GatewayOrderId = $"MOCK-ORD-SEED-{b.BillId:D6}",
                    GatewayPaymentId = $"MOCK-PAY-SEED-{b.BillId:D6}",
                    ReceiptNumber = $"RCP-SEED-{b.BillId:D6}",
                    CreatedAtUtc = paidAt,
                    VerifiedAtUtc = paidAt,
                    CompletedAtUtc = paidAt,
                    ConcurrencyStamp = Guid.NewGuid()
                };
            })
            .ToList();

    private static bool AssignMissingMeterCoordinates(IEnumerable<Zone> zones, IEnumerable<Meter> meters)
    {
        var zoneLookup = zones
            .Where(z => z.Latitude.HasValue && z.Longitude.HasValue)
            .ToDictionary(z => z.ZoneId);
        var updated = false;

        foreach (var group in meters.GroupBy(m => m.ZoneId))
        {
            if (!zoneLookup.TryGetValue(group.Key, out var zone))
            {
                continue;
            }

            var index = 0;
            foreach (var meter in group)
            {
                if (meter.Latitude.HasValue && meter.Longitude.HasValue)
                {
                    index++;
                    continue;
                }

                var angle = index * 2.399963229728653; // golden angle in radians
                var radius = 0.004 + (index % 6) * 0.0032;
                var latOffset = Math.Round((decimal)(Math.Sin(angle) * radius), 6);
                var lngOffset = Math.Round((decimal)(Math.Cos(angle) * radius), 6);
                meter.Latitude ??= Math.Clamp(zone.Latitude!.Value + latOffset, -90m, 90m);
                meter.Longitude ??= Math.Clamp(zone.Longitude!.Value + lngOffset, -180m, 180m);
                updated = true;
                index++;
            }
        }

        return updated;
    }

    private static string BuildSyntheticEmail(string fullName)
    {
        var parts = fullName
            .Replace("'", string.Empty)
            .ToLowerInvariant()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return $"{string.Join('.', parts)}@example.com";
    }

    private static async Task<bool> BackfillMissingDatasetsAsync(
        MdmsDbContext context,
        UserManager<User> userManager,
        SingleRoleAssignmentService roleService,
        string? developmentPassword,
        CancellationToken cancellationToken)
    {
        var nowUtc = DateTime.UtcNow;
        var changed = false;

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        // Backfill missing zone coordinates
        var zones = await context.Zones.ToListAsync(cancellationToken);
        foreach (var zone in zones)
        {
            var match = ZoneCatalog.FirstOrDefault(z => string.Equals(z.Name, zone.ZoneName, StringComparison.OrdinalIgnoreCase));
            if (match != default && (!zone.Latitude.HasValue || !zone.Longitude.HasValue))
            {
                zone.Latitude ??= match.Latitude;
                zone.Longitude ??= match.Longitude;
                changed = true;
            }
        }

        // Backfill missing meter coordinates around each zone's coordinates
        var metersWithoutCoords = await context.Meters
            .Where(m => m.Latitude == null || m.Longitude == null)
            .OrderBy(m => m.MeterId)
            .ToListAsync(cancellationToken);
        if (AssignMissingMeterCoordinates(zones, metersWithoutCoords))
        {
            changed = true;
        }

        // Backfill missing default ZoneSettings for zones without a ZoneSetting row (never overwrite existing)
        var existingZoneSettingIds = await context.ZoneSettings
            .Select(zs => zs.ZoneId)
            .ToHashSetAsync(cancellationToken);
        var missingZoneSettings = zones
            .Where(z => !existingZoneSettingIds.Contains(z.ZoneId))
            .Select(z => ZoneSettingDefaults.CreateDefault(z.ZoneId))
            .ToList();
        if (missingZoneSettings.Count > 0)
        {
            context.ZoneSettings.AddRange(missingZoneSettings);
            changed = true;
        }

        var users = await context.Users.OrderBy(u => u.Id).ToListAsync(cancellationToken);

        // Ensure every seeded user has normalized Identity fields and its single authoritative role
        var userRolesById = await context.UserRoles
            .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => new { ur.UserId, RoleName = r.Name! })
            .ToDictionaryAsync(x => x.UserId, x => x.RoleName, cancellationToken);

        var zoneAdminEmails = ZoneAdminCatalog.Select(z => z.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var user in users)
        {
            if (!userRolesById.TryGetValue(user.Id, out var assignedRole))
            {
                var inferredRole = string.Equals(user.Email, "vikram.kulkarni@example.com", StringComparison.OrdinalIgnoreCase)
                    ? MdmsRoles.EnterpriseAdmin
                    : (user.Email is not null && zoneAdminEmails.Contains(user.Email))
                        ? MdmsRoles.ZoneAdmin
                        : MdmsRoles.Consumer;

                await roleService.SetSingleRoleAsync(user, inferredRole, cancellationToken);
                userRolesById[user.Id] = inferredRole;
                changed = true;
            }

            if (string.IsNullOrWhiteSpace(user.UserName) && !string.IsNullOrWhiteSpace(user.Email))
            {
                user.UserName = user.Email;
                user.NormalizedUserName = userManager.NormalizeName(user.Email);
                user.NormalizedEmail = userManager.NormalizeEmail(user.Email);
                changed = true;
            }

            if (string.IsNullOrEmpty(user.PasswordHash))
            {
                if (string.IsNullOrWhiteSpace(developmentPassword))
                {
                    throw new InvalidOperationException(
                        "Development seed password is not configured for upgrading legacy users without PasswordHash. " +
                        "Configure 'Seed:DefaultPassword' via .NET User Secrets or the Seed__DefaultPassword environment variable.");
                }

                var passwordResult = await userManager.AddPasswordAsync(user, developmentPassword);
                if (!passwordResult.Succeeded)
                {
                    var errors = string.Join("; ", passwordResult.Errors.Select(e => e.Description));
                    throw new InvalidOperationException($"Failed to set initial Identity password for '{user.Email}': {errors}");
                }
                if (!user.EmailConfirmed && !string.Equals(user.Status, "Pending", StringComparison.OrdinalIgnoreCase))
                {
                    user.EmailConfirmed = true;
                }
                changed = true;
            }
        }

        var existingPrefUserIds = await context.UserNotificationPreferences
            .Select(p => p.UserId)
            .ToHashSetAsync(cancellationToken);
        var missingPrefs = BuildNotificationPreferences(
            users.Where(u => !existingPrefUserIds.Contains(u.Id)),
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
            users.Where(u => !existingHistoryUserIds.Contains(u.Id)),
            userRolesById);

        if (missingHistories.Count > 0)
        {
            context.UserStatusHistories.AddRange(missingHistories);
            changed = true;
        }

        var meters = await context.Meters.OrderBy(m => m.MeterId).ToListAsync(cancellationToken);
        var hourlyMeterIds = GetHourlyMeterIds(meters);
        var hourlyWindowStartUtc = new DateTime(
            HourlyWindowStartDate.Year,
            HourlyWindowStartDate.Month,
            HourlyWindowStartDate.Day,
            0, 0, 0, DateTimeKind.Utc);

        // Remove any legacy daily 23:59 rollup readings on hourly meters within the extended hourly window
        // before inserting 24 hourly readings for those days, preventing double-counting.
        var obsoleteDailyRollups = await context.MeterReadings
            .Where(r => hourlyMeterIds.Contains(r.MeterId)
                && r.ReadingTime >= hourlyWindowStartUtc
                && r.ReadingTime.Hour == 23
                && r.ReadingTime.Minute == 59)
            .ToListAsync(cancellationToken);

        if (obsoleteDailyRollups.Count > 0)
        {
            context.MeterReadings.RemoveRange(obsoleteDailyRollups);
            changed = true;
        }

        var obsoleteIds = obsoleteDailyRollups.Select(r => r.ReadingId).ToHashSet();
        var existingReadingKeys = (await context.MeterReadings
            .Where(r => !obsoleteIds.Contains(r.ReadingId))
            .Select(r => new { r.MeterId, r.ReadingTime })
            .ToListAsync(cancellationToken))
            .Select(r => (r.MeterId, r.ReadingTime))
            .ToHashSet();

        var zoneNameById = await context.Zones
            .AsNoTracking()
            .ToDictionaryAsync(z => z.ZoneId, z => z.ZoneName, cancellationToken);
        var missingReadings = BuildMeterReadings(meters, zoneNameById, existingReadingKeys, out _);
        if (missingReadings.Count > 0)
        {
            context.MeterReadings.AddRange(missingReadings);
            changed = true;
        }

        // Backfill missing default RolePermissions (never overwrite existing customized entries)
        var existingPermissionKeys = (await context.RolePermissions
            .Select(p => new { p.RoleName, p.PermissionKey })
            .ToListAsync(cancellationToken))
            .Select(p => (p.RoleName, p.PermissionKey))
            .ToHashSet();
        var missingPermissions = RolePermissionDefaults.CreateAll(nowUtc)
            .Where(p => !existingPermissionKeys.Contains((p.RoleName, p.PermissionKey)))
            .ToList();
        if (missingPermissions.Count > 0)
        {
            context.RolePermissions.AddRange(missingPermissions);
            changed = true;
        }

        // Regenerate meter-level bills & mock payments if Bills table was cleared during Phase 2 -> Phase 3 migration
        var hasBills = await context.Bills.AnyAsync(cancellationToken);
        if (!hasBills && meters.Count > 0)
        {
            var allReadings = await context.MeterReadings
                .AsNoTracking()
                .Where(r => r.ReadingTime >= new DateTime(2025, 11, 1, 0, 0, 0, DateTimeKind.Utc)
                    && r.ReadingTime <= new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc))
                .ToListAsync(cancellationToken);
            var (bills, pendingBillDays) = BuildSeedMeterBillsAndDays(meters, allReadings, nowUtc);
            context.Bills.AddRange(bills);
            await context.SaveChangesAsync(cancellationToken);

            foreach (var (bill, day) in pendingBillDays)
            {
                day.BillId = bill.BillId;
            }
            context.BillDays.AddRange(pendingBillDays.Select(x => x.Day));
            await context.SaveChangesAsync(cancellationToken);

            var mockPayments = BuildSeedMockPayments(bills, nowUtc);
            context.PaymentTransactions.AddRange(mockPayments);
            changed = true;
        }

        // Backfill simulated NotificationDeliveries for existing seeded notifications if none exist yet
        if (!await context.NotificationDeliveries.AnyAsync(cancellationToken))
        {
            var existingNotifications = await context.Notifications
                .OrderBy(n => n.NotificationId)
                .ToListAsync(cancellationToken);
            if (existingNotifications.Count > 0)
            {
                context.NotificationDeliveries.AddRange(existingNotifications.Select(n => new NotificationDelivery
                {
                    NotificationId = n.NotificationId,
                    EventId = $"seed-notif-{n.NotificationId}",
                    RecipientUserId = n.UserId,
                    NotificationType = n.Type ?? "Billing",
                    Channel = "InApp",
                    Status = "Simulated",
                    AttemptCount = 1,
                    LastAttemptAtUtc = n.CreatedAt ?? nowUtc,
                    ProviderAcceptedAtUtc = n.CreatedAt ?? nowUtc,
                    CreatedAtUtc = n.CreatedAt ?? nowUtc
                }));
                changed = true;
            }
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
            UserId = u.Id,
            EmailNotifications = true,
            Smsnotifications = u.Id % 2 == 1,
            UpdatedAt = nowUtc
        }).ToList();

    private static List<UserStatusHistory> BuildStatusHistories(
        IEnumerable<User> users,
        IReadOnlyDictionary<int, string> userRolesById)
    {
        var histories = new List<UserStatusHistory>();
        foreach (var user in users)
        {
            var role = userRolesById.GetValueOrDefault(user.Id, MdmsRoles.Consumer);
            var joinDate = (user.Id % 3 == 0)
                ? new DateTime(2025, 2, 1, 0, 0, 0, DateTimeKind.Utc)
                : new DateTime(2024, 1, 15, 0, 0, 0, DateTimeKind.Utc);

            if (string.Equals(user.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
            {
                var deactivatedAt = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc);
                histories.Add(new UserStatusHistory
                {
                    UserId = user.Id,
                    Status = "Active",
                    EffectiveFrom = joinDate,
                    EffectiveTo = deactivatedAt,
                    Notes = "Initial active account period"
                });
                histories.Add(new UserStatusHistory
                {
                    UserId = user.Id,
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
                    UserId = user.Id,
                    Status = "Pending",
                    EffectiveFrom = new DateTime(2026, 9, 1, 0, 0, 0, DateTimeKind.Utc),
                    EffectiveTo = null,
                    Notes = "Pending meter commissioning"
                });
            }
            else if (role == MdmsRoles.Consumer && user.Id % 13 == 0)
            {
                var suspendedAt = new DateTime(2025, 5, 1, 0, 0, 0, DateTimeKind.Utc);
                var reactivatedAt = new DateTime(2026, 1, 15, 0, 0, 0, DateTimeKind.Utc);
                histories.Add(new UserStatusHistory
                {
                    UserId = user.Id,
                    Status = "Active",
                    EffectiveFrom = joinDate,
                    EffectiveTo = suspendedAt,
                    Notes = "Initial active account period"
                });
                histories.Add(new UserStatusHistory
                {
                    UserId = user.Id,
                    Status = "Deactivated",
                    EffectiveFrom = suspendedAt,
                    EffectiveTo = reactivatedAt,
                    Notes = "Temporary disconnection during 2025"
                });
                histories.Add(new UserStatusHistory
                {
                    UserId = user.Id,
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
                    UserId = user.Id,
                    Status = "Active",
                    EffectiveFrom = joinDate,
                    EffectiveTo = null,
                    Notes = "Active consumer/admin account"
                });
            }
        }

        return histories;
    }

    private static HashSet<int> GetHourlyMeterIds(IEnumerable<Meter> meters) =>
        meters
            .GroupBy(m => m.ZoneId)
            .SelectMany(g => g.OrderBy(m => m.MeterId).Take(3))
            .Select(m => m.MeterId)
            .ToHashSet();

    /// <summary>
    /// Regenerates seeded meter readings within the seed date window using the current consumption model
    /// without altering users, bills, alerts, or any readings recorded after the seed window.
    /// </summary>
    public static async Task<int> RefreshSeededMeterReadingsAsync(
        MdmsDbContext context,
        CancellationToken cancellationToken = default)
    {
        var zones = await context.Zones
            .AsNoTracking()
            .ToDictionaryAsync(z => z.ZoneId, z => z.ZoneName, cancellationToken);
        var meters = await context.Meters
            .OrderBy(m => m.MeterId)
            .ToListAsync(cancellationToken);

        if (meters.Count == 0)
        {
            return 0;
        }

        var windowStartUtc = new DateTime(
            ReadingStartDate.Year,
            ReadingStartDate.Month,
            ReadingStartDate.Day,
            0, 0, 0, DateTimeKind.Utc);
        var windowEndUtc = new DateTime(
            SeedReferenceDate.Year,
            SeedReferenceDate.Month,
            SeedReferenceDate.Day,
            23, 59, 59, DateTimeKind.Utc);

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

        await context.MeterReadings
            .Where(r => r.ReadingTime >= windowStartUtc && r.ReadingTime <= windowEndUtc)
            .ExecuteDeleteAsync(cancellationToken);

        var refreshedReadings = BuildMeterReadings(meters, zones, existingKeys: null, out var latestByMeter);
        context.MeterReadings.AddRange(refreshedReadings);

        var postWindowLatest = await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.ReadingTime > windowEndUtc)
            .GroupBy(r => r.MeterId)
            .Select(g => new { MeterId = g.Key, MaxTime = g.Max(r => r.ReadingTime) })
            .ToDictionaryAsync(x => x.MeterId, cancellationToken);

        foreach (var meter in meters)
        {
            if (!postWindowLatest.ContainsKey(meter.MeterId) && latestByMeter.TryGetValue(meter.MeterId, out var latest))
            {
                meter.LastReading = latest;
            }
        }

        await context.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return refreshedReadings.Count;
    }

    private static List<MeterReading> BuildMeterReadings(
        List<Meter> meters,
        IReadOnlyDictionary<int, string> zoneNamesById,
        HashSet<(int MeterId, DateTime ReadingTime)>? existingKeys,
        out Dictionary<int, decimal> latestByMeter)
    {
        var readings = new List<MeterReading>();
        latestByMeter = new Dictionary<int, decimal>(meters.Count);

        var hourlyMeterIds = GetHourlyMeterIds(meters);

        foreach (var meter in meters.OrderBy(m => m.MeterId))
        {
            var cumulative = 1000.0m + (meter.MeterId * 25m);
            var isHourlyMeter = hourlyMeterIds.Contains(meter.MeterId);
            var zoneName = zoneNamesById.TryGetValue(meter.ZoneId, out var name) ? name : string.Empty;

            for (var date = ReadingStartDate; date <= SeedReferenceDate; date = date.AddDays(1))
            {
                var dailyBase = ComputeSeedDailyConsumption(meter.MeterId, meter.ZoneId, zoneName, date);

                if (isHourlyMeter && date >= HourlyWindowStartDate)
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

    private static decimal ComputeSeedDailyConsumption(int meterId, int zoneId, string zoneName, DateOnly date)
    {
        var meterBase = 6.0m + ((meterId * 17 + date.Month * 5 + date.Day * 3) % 70) / 10.0m;

        var zoneFactor = zoneName switch
        {
            "Mangalore" => 1.38m,
            "Surathkal" => 1.16m,
            "Udupi" => 0.90m,
            "Mulki" => 0.62m,
            _ => 1.00m
        };

        var monthFactor = date.Month switch
        {
            1 => 0.92m,
            2 => 0.98m,
            3 => 1.14m,
            4 => 1.24m,
            5 => 1.20m,
            6 => 0.86m,
            7 => 0.78m,
            8 => 0.82m,
            9 => 0.94m,
            10 => 1.06m,
            11 => 1.12m,
            12 => 0.96m,
            _ => 1.00m
        };

        var isUrbanOrIndustrial = zoneName is "Mangalore" or "Surathkal";
        var dowFactor = date.DayOfWeek switch
        {
            DayOfWeek.Monday => isUrbanOrIndustrial ? 1.08m : 0.96m,
            DayOfWeek.Tuesday => isUrbanOrIndustrial ? 1.12m : 0.94m,
            DayOfWeek.Wednesday => isUrbanOrIndustrial ? 1.10m : 0.90m,
            DayOfWeek.Thursday => isUrbanOrIndustrial ? 1.14m : 0.92m,
            DayOfWeek.Friday => isUrbanOrIndustrial ? 1.06m : 1.08m,
            DayOfWeek.Saturday => isUrbanOrIndustrial ? 0.88m : 1.10m,
            DayOfWeek.Sunday => isUrbanOrIndustrial ? 0.74m : 0.84m,
            _ => 1.00m
        };

        // Deterministic zone-day wave + occasional peak/dip days for realistic heatmap contrast
        var hash = Math.Abs((zoneId * 73856093) ^ (date.Year * 19349663) ^ (date.Month * 83492791) ^ (date.Day * 297121507));
        var bucket = hash % 100;
        var dayWave = bucket switch
        {
            < 15 => 0.70m + (bucket % 9) * 0.01m,       // ~15% cooler days (0.70 - 0.78)
            >= 85 => 1.22m + ((bucket - 85) % 11) * 0.01m, // ~15% peak days (1.22 - 1.32)
            _ => 0.86m + ((bucket - 15) % 30) * 0.01m  // normal variation (0.86 - 1.15)
        };

        var scaled = meterBase * zoneFactor * monthFactor * dowFactor * dayWave;
        return Math.Round(Math.Clamp(scaled, 1.50m, 24.50m), 2);
    }
}
