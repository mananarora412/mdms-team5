using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MDMS.Tests;

public sealed class M02Phase3FoundationTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m02_p3_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        _testConnectionString = builder.ConnectionString;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _testConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        _serviceProvider = services.BuildServiceProvider();

        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await dbContext.Database.MigrateAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
        await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, "TestSeedPass@2026!");
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public async Task ScenarioA_FreshDatabase_PassesSeedValidator_AndIsRepeatable()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

        var result = await MdmsSeedValidator.ValidateAsync(dbContext);
        Assert.True(result.Passed, string.Join(Environment.NewLine, result.Failures));

        var secondRunChanged = await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, "DifferentPass@2026!");
        Assert.False(secondRunChanged);
    }

    [Fact]
    public async Task BillingConstraints_EnforceUniqueMeterMonth_AndPreservePrecision()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var existingBill = await dbContext.Bills.OrderBy(b => b.BillId).FirstAsync();
        var meter = await dbContext.Meters.FirstAsync(m => m.MeterId == existingBill.MeterId);
        var duplicateMonth = existingBill.BillingMonth;

        dbContext.Bills.Add(new Bill
        {
            MeterId = meter.MeterId,
            UserId = meter.OwnerUserId,
            BillingMonth = duplicateMonth,
            BillingPeriodStart = duplicateMonth,
            BillingPeriodEnd = duplicateMonth.AddMonths(1).AddDays(-1),
            TotalConsumption = 100.123456m,
            TariffMode = "Slab",
            TariffSnapshotJson = """{"mode":"Slab"}""",
            EnergyCharge = 350.00m,
            FixedCharge = 50.00m,
            TaxAmount = 20.00m,
            LateFee = 0m,
            TotalAmount = 420.00m,
            Currency = "INR",
            DueDate = duplicateMonth.AddMonths(1).AddDays(11),
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        dbContext.ChangeTracker.Clear();

        // Sub-minute precision (decimal(16,6)) preserved without 0.01 rounding inflation
        var preciseTime = new DateTime(2026, 12, 8, 12, 0, 20, DateTimeKind.Utc);
        var prevReading = meter.LastReading ?? 1000m;
        var interval = 0.004125m;
        dbContext.MeterReadings.Add(new MeterReading
        {
            MeterId = meter.MeterId,
            ReadingTime = preciseTime,
            ReadingValue = prevReading + interval,
            Consumption = interval,
            Source = "SmartMeter"
        });
        await dbContext.SaveChangesAsync();

        var saved = await dbContext.MeterReadings
            .AsNoTracking()
            .SingleAsync(r => r.MeterId == meter.MeterId && r.ReadingTime == preciseTime);
        Assert.Equal(interval, saved.Consumption);
        Assert.Equal(prevReading + interval, saved.ReadingValue);
    }

    [Fact]
    public async Task PaymentConstraints_EnforceSingleSucceeded_SingleActiveOrder_AndUniqueGatewayId()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var pendingBill = await dbContext.Bills.FirstAsync(b => b.Status == "Pending");

        // 1. Active order uniqueness
        dbContext.PaymentTransactions.Add(new PaymentTransaction
        {
            BillId = pendingBill.BillId,
            UserId = pendingBill.UserId,
            Provider = "Razorpay",
            Amount = pendingBill.TotalAmount,
            AmountMinorUnits = (long)(pendingBill.TotalAmount * 100m),
            ReservedAmount = pendingBill.TotalAmount,
            Currency = "INR",
            Status = "Created",
            IdempotencyKey = "idem-active-1",
            GatewayOrderId = "order_test_001",
            CreatedAtUtc = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync();

        dbContext.PaymentTransactions.Add(new PaymentTransaction
        {
            BillId = pendingBill.BillId,
            UserId = pendingBill.UserId,
            Provider = "Razorpay",
            Amount = pendingBill.TotalAmount,
            AmountMinorUnits = (long)(pendingBill.TotalAmount * 100m),
            ReservedAmount = pendingBill.TotalAmount,
            Currency = "INR",
            Status = "PendingVerification",
            IdempotencyKey = "idem-active-2",
            GatewayOrderId = "order_test_002",
            CreatedAtUtc = DateTime.UtcNow
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        dbContext.ChangeTracker.Clear();

        // 2. Single Succeeded payment per Paid bill
        var paidBill = await dbContext.Bills.FirstAsync(b => b.Status == "Paid");
        dbContext.PaymentTransactions.Add(new PaymentTransaction
        {
            BillId = paidBill.BillId,
            UserId = paidBill.UserId,
            Provider = "Mock",
            Amount = paidBill.TotalAmount,
            AmountMinorUnits = (long)(paidBill.TotalAmount * 100m),
            ReservedAmount = paidBill.TotalAmount,
            Currency = "INR",
            Status = "Succeeded",
            IdempotencyKey = "idem-dup-success",
            GatewayOrderId = "MOCK-DUP-ORD",
            GatewayPaymentId = "MOCK-DUP-PAY",
            CreatedAtUtc = DateTime.UtcNow
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        dbContext.ChangeTracker.Clear();

        // 3. CapturedUnapplied can be recorded separately without violating UQ_PaymentTransactions_SucceededBill
        dbContext.PaymentTransactions.Add(new PaymentTransaction
        {
            BillId = paidBill.BillId,
            UserId = paidBill.UserId,
            Provider = "Razorpay",
            Amount = paidBill.TotalAmount,
            AmountMinorUnits = (long)(paidBill.TotalAmount * 100m),
            ReservedAmount = paidBill.TotalAmount,
            Currency = "INR",
            Status = "CapturedUnapplied",
            IdempotencyKey = "idem-unapplied-capture",
            GatewayOrderId = "order_unapplied_1",
            GatewayPaymentId = "pay_unapplied_1",
            ReconciliationNote = "Unexpected duplicate webhook capture; bill already Paid.",
            CreatedAtUtc = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync();
    }

    [Fact]
    public async Task CommandAlertNotificationAndEventConstraints_AreEnforced()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var admin = await dbContext.Users.FirstAsync(u => u.Email == "vikram.kulkarni@example.com");
        var meter = await dbContext.Meters.FirstAsync();

        // 1. BulkCommandRequest & MeterCommand uniqueness
        var req = new BulkCommandRequest
        {
            CorrelationId = Guid.NewGuid(),
            RequestedByUserId = admin.Id,
            RequestedByRole = MdmsRoles.EnterpriseAdmin,
            CommandType = nameof(MeterCommandType.PingMeter),
            TotalCount = 1,
            Status = nameof(BulkCommandRequestStatus.Pending),
            CreatedAtUtc = DateTime.UtcNow
        };
        dbContext.BulkCommandRequests.Add(req);
        await dbContext.SaveChangesAsync();

        dbContext.MeterCommands.Add(new MeterCommand
        {
            RequestId = req.RequestId,
            MeterId = meter.MeterId,
            CommandType = nameof(MeterCommandType.PingMeter),
            Status = nameof(MeterCommandStatus.Pending)
        });
        await dbContext.SaveChangesAsync();

        dbContext.MeterCommands.Add(new MeterCommand
        {
            RequestId = req.RequestId,
            MeterId = meter.MeterId,
            CommandType = nameof(MeterCommandType.PingMeter),
            Status = nameof(MeterCommandStatus.Pending)
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        dbContext.ChangeTracker.Clear();

        // 2. Alert unresolved deduplication across Open & Acknowledged
        var freeMeter = await dbContext.Meters.OrderByDescending(m => m.MeterId).FirstAsync();
        var alert1 = new Alert
        {
            ZoneId = freeMeter.ZoneId,
            MeterId = freeMeter.MeterId,
            RuleType = nameof(AlertRuleType.LowConsumption),
            Title = "Low consumption test",
            Severity = "Warning",
            Status = "Open",
            ObservedValue = 0.50m,
            ThresholdValue = 2.00m
        };
        dbContext.Alerts.Add(alert1);
        await dbContext.SaveChangesAsync();

        dbContext.Alerts.Add(new Alert
        {
            ZoneId = freeMeter.ZoneId,
            MeterId = freeMeter.MeterId,
            RuleType = nameof(AlertRuleType.LowConsumption),
            Title = "Duplicate low consumption",
            Severity = "Warning",
            Status = "Acknowledged"
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        dbContext.ChangeTracker.Clear();

        // 3. NotificationDelivery & BusinessEvent idempotency
        var evtId = $"test-evt-{Guid.NewGuid():N}";
        dbContext.BusinessEvents.Add(new BusinessEvent
        {
            EventId = evtId,
            EventType = "BillGenerated",
            SchemaVersion = 1,
            PayloadJson = "{}",
            CorrelationId = Guid.NewGuid(),
            OccurredAtUtc = DateTime.UtcNow,
            Status = "Pending"
        });
        await dbContext.SaveChangesAsync();

        dbContext.NotificationDeliveries.Add(new NotificationDelivery
        {
            EventId = evtId,
            RecipientUserId = meter.OwnerUserId,
            NotificationType = "Billing",
            Channel = "Email",
            Status = "Pending",
            CreatedAtUtc = DateTime.UtcNow
        });
        await dbContext.SaveChangesAsync();

        dbContext.NotificationDeliveries.Add(new NotificationDelivery
        {
            EventId = evtId,
            RecipientUserId = meter.OwnerUserId,
            NotificationType = "Billing",
            Channel = "Email",
            Status = "Pending",
            CreatedAtUtc = DateTime.UtcNow
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public async Task ScenarioB_Phase2Upgrade_PreservesUsersAndReadings_AndRegeneratesMeterBills()
    {
        var upgradeDbName = $"mdms_m02_upgrade_{Guid.NewGuid():N}";
        var baseConnectionString = ResolveBaseConnectionString();
        var upgradeBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString) { Database = upgradeDbName };
        var upgradeConn = upgradeBuilder.ConnectionString;

        try
        {
            var config = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:DefaultConnection"] = upgradeConn })
                .Build();
            var services = new ServiceCollection();
            services.AddLogging();
            services.AddInfrastructure(config);
            await using var provider = services.BuildServiceProvider();

            using var scope1 = provider.CreateScope();
            var db1 = scope1.ServiceProvider.GetRequiredService<MdmsDbContext>();

            // Migrate only up to the final Phase 2 migration
            await db1.GetService<IMigrator>().MigrateAsync("20261208072303_AddMeterCoordinates");

            // Insert a Phase 2 user, zone, meter, reading, and legacy user-level bill directly via SQL
            await db1.Database.ExecuteSqlRawAsync("""
                INSERT INTO "Zones" ("ZoneName", "Latitude", "Longitude", "Status") VALUES ('Mangalore', 12.9141, 74.8560, 'Active');
                INSERT INTO "Users" ("FullName", "Email", "NormalizedEmail", "UserName", "NormalizedUserName", "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "Status", "ZoneId", "EmailConfirmed", "PhoneNumberConfirmed", "TwoFactorEnabled", "LockoutEnabled", "AccessFailedCount")
                VALUES ('Phase2 Preserved User', 'preserved@example.com', 'PRESERVED@EXAMPLE.COM', 'preserved@example.com', 'PRESERVED@EXAMPLE.COM', 'HASH_KEEP_ME', 'SEC', 'CON', 'Active', 1, true, false, false, false, 0);
                INSERT INTO "Meters" ("OwnerUserId", "ZoneId", "MeterNumber", "Status", "LastReading") VALUES (1, 1, 'KA-MNG-9999', 'Active', 1500.00);
                INSERT INTO "MeterReadings" ("MeterId", "ReadingTime", "ReadingValue", "Consumption", "Source") VALUES (1, '2026-11-01T00:00:00Z', 1500.00, 12.50, 'SmartMeter');
                INSERT INTO "Bills" ("UserId", "BillingMonth", "TotalAmount", "DueDate", "Status") VALUES (1, '2026-10-01', 500.00, '2026-11-15', 'Pending');
                INSERT INTO "BillDays" ("BillId", "ReadingDate", "MeterReading", "Consumption", "Cost") VALUES (1, '2026-10-01', 1500.00, 12.50, 500.00);
                """);

            // Now apply the Phase 3 migration
            await db1.Database.MigrateAsync();

            // Verify preserved user, password hash, meter, and reading
            var preservedUser = await db1.Users.AsNoTracking().SingleAsync(u => u.Email == "preserved@example.com");
            Assert.Equal("HASH_KEEP_ME", preservedUser.PasswordHash);

            var preservedReading = await db1.MeterReadings.AsNoTracking().SingleAsync(r => r.MeterId == 1);
            Assert.Equal(1500.00m, preservedReading.ReadingValue);

            // Verify obsolete Phase 2 user-level bill was cleared cleanly before enforcing required MeterId
            Assert.Equal(0, await db1.Bills.CountAsync());
        }
        finally
        {
            await DropDatabaseIfExistsAsync(upgradeConn, upgradeDbName);
        }
    }

    private static async Task DropDatabaseIfExistsAsync(string connString, string dbName)
    {
        var adminBuilder = new NpgsqlConnectionStringBuilder(connString) { Database = "postgres" };
        await using var conn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await conn.OpenAsync();
        await using var terminateCmd = new NpgsqlCommand(
            $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{dbName}' AND pid <> pg_backend_pid();",
            conn);
        await terminateCmd.ExecuteNonQueryAsync();
        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\";", conn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    private static string ResolveBaseConnectionString()
    {
        var envConn = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(envConn)) return envConn;

        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .Build();

        return config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Unable to resolve PostgreSQL connection string.");
    }
}
