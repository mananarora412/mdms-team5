using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Persistence;
using MDMS.Worker.HostedServices;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Tests;

public sealed class M06ScheduledAndOverdueTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m06_3_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;
    private MutableTimeProvider _timeProvider = null!;

    private int _zoneId;
    private int _consumerId;
    private int _slab256MeterId;
    private int _fixedMeterId;
    private int _paidMeterId;
    private int _reservedMeterId;
    private int _capturedMeterId;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        _testConnectionString = builder.ConnectionString;

        // Start on 1st of December 2026 00:05 IST (2026-11-30T18:35:00Z)
        _timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 11, 30, 18, 35, 0, TimeSpan.Zero));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _testConnectionString,
                ["BillingScheduler:Enabled"] = "true",
                ["BillingScheduler:CheckIntervalMinutes"] = "60",
                ["BillingScheduler:EnableMonthlyGeneration"] = "true",
                ["BillingScheduler:EnableMissedScheduleCatchUp"] = "true",
                ["BillingScheduler:EnableOverdueProcessing"] = "true",
                ["BillingScheduler:OverdueCheckIntervalMinutes"] = "60",
                ["BillingScheduler:GenerationBatchSize"] = "50",
                ["BillingScheduler:OverdueBatchSize"] = "100",
                ["BillingScheduler:OperationTimeoutSeconds"] = "120"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_timeProvider);

        _serviceProvider = services.BuildServiceProvider();

        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await dbContext.Database.MigrateAsync();
        await SeedTestDataAsync(dbContext);
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public void BillingSchedulerOptions_Validation_EnforcesBounds()
    {
        Assert.True(BillingSchedulerOptions.TryValidate(new BillingSchedulerOptions(), out _));
        Assert.False(BillingSchedulerOptions.TryValidate(new BillingSchedulerOptions { CheckIntervalMinutes = 0 }, out _));
        Assert.False(BillingSchedulerOptions.TryValidate(new BillingSchedulerOptions { OverdueCheckIntervalMinutes = 2000 }, out _));
        Assert.False(BillingSchedulerOptions.TryValidate(new BillingSchedulerOptions { GenerationBatchSize = 0 }, out _));
        Assert.False(BillingSchedulerOptions.TryValidate(new BillingSchedulerOptions { OverdueBatchSize = 5000 }, out _));
        Assert.False(BillingSchedulerOptions.TryValidate(new BillingSchedulerOptions { OperationTimeoutSeconds = 2 }, out _));
    }

    [Fact]
    public async Task ScheduledMonthlyBilling_CatchUp_GracefulShutdown_And_OverdueLifecycle_VerifyEndToEnd()
    {
        var scopeFactory = _serviceProvider.GetRequiredService<IServiceScopeFactory>();
        var options = _serviceProvider.GetRequiredService<IOptions<BillingSchedulerOptions>>();

        // 1. Disabled hosted services exit cleanly on StartAsync/StopAsync
        var disabledOpts = Options.Create(new BillingSchedulerOptions { Enabled = false });
        using (var disabledMonthly = new MonthlyBillingHostedService(scopeFactory, disabledOpts, _timeProvider, NullLogger<MonthlyBillingHostedService>.Instance))
        using (var disabledOverdue = new OverdueBillHostedService(scopeFactory, disabledOpts, NullLogger<OverdueBillHostedService>.Instance))
        {
            await disabledMonthly.StartAsync(CancellationToken.None);
            await disabledOverdue.StartAsync(CancellationToken.None);
            await disabledMonthly.StopAsync(CancellationToken.None);
            await disabledOverdue.StopAsync(CancellationToken.None);
        }

        // 2. Missed-schedule catch-up: advance to Dec 5, 2026 (missed Dec 1) -> generates ONLY latest completed month (2026-11), not 2026-10
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 5, 6, 0, 0, TimeSpan.Zero));

        using var monthlyService = new MonthlyBillingHostedService(scopeFactory, options, _timeProvider, NullLogger<MonthlyBillingHostedService>.Instance);
        var catchUpResult = await monthlyService.RunCheckOnceAsync(CancellationToken.None);
        Assert.NotNull(catchUpResult);
        Assert.Equal("2026-11", catchUpResult.BillingMonth);
        Assert.Equal(5, catchUpResult.GeneratedCount);

        // Repeated run is idempotent
        var repeatCatchUp = await monthlyService.RunCheckOnceAsync(CancellationToken.None);
        Assert.NotNull(repeatCatchUp);
        Assert.Equal(0, repeatCatchUp.GeneratedCount);
        Assert.Equal(5, repeatCatchUp.SkippedCount);

        // Verify 2026-10 was NOT auto-generated by bounded catch-up
        using (var checkScope = _serviceProvider.CreateScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.Equal(0, await db.Bills.CountAsync(b => b.BillingMonth == new DateOnly(2026, 10, 1)));

            var slabBill = await db.Bills.SingleAsync(b => b.MeterId == _slab256MeterId);
            Assert.Equal(1276.80m, slabBill.TotalAmount);
            Assert.Equal(0.00m, slabBill.LateFee);
            Assert.Equal("Pending", slabBill.Status);
            Assert.Equal(new DateOnly(2026, 12, 12), slabBill.DueDate);

            // Create a Fixed-mode bill for _fixedMeterId in 2026-10 (historical, past due date 2026-11-12)
            var setting = await db.EnterpriseSettings.FirstAsync();
            setting.TariffMode = "Fixed";
            setting.FixedTariffRate = 5.00m;
            await db.SaveChangesAsync();

            var billingSvc = checkScope.ServiceProvider.GetRequiredService<IBillingService>();
            var octFixed = await billingSvc.GenerateMonthlyBillsAsync(
                new GenerateBillsRequest("2026-10", MeterIds: [_fixedMeterId]),
                actorUserId: null);
            Assert.Equal(1, octFixed.GeneratedCount);

            // Mark _paidMeterId's Nov bill as Paid, add active reservation on _reservedMeterId, and CapturedUnapplied on _capturedMeterId
            var paidBill = await db.Bills.SingleAsync(b => b.MeterId == _paidMeterId);
            paidBill.Status = "Paid";
            paidBill.PaidOn = new DateOnly(2026, 12, 6);
            db.PaymentTransactions.Add(new PaymentTransaction
            {
                BillId = paidBill.BillId,
                UserId = _consumerId,
                Provider = "Mock",
                Amount = paidBill.TotalAmount,
                AmountMinorUnits = (long)(paidBill.TotalAmount * 100m),
                ReservedAmount = paidBill.TotalAmount,
                Currency = "INR",
                Status = "Succeeded",
                IdempotencyKey = "paid-seed-key"
            });

            var reservedBill = await db.Bills.SingleAsync(b => b.MeterId == _reservedMeterId);
            db.PaymentTransactions.Add(new PaymentTransaction
            {
                BillId = reservedBill.BillId,
                UserId = _consumerId,
                Provider = "Razorpay",
                Amount = reservedBill.TotalAmount,
                AmountMinorUnits = (long)(reservedBill.TotalAmount * 100m),
                ReservedAmount = reservedBill.TotalAmount,
                Currency = "INR",
                Status = "Created",
                IdempotencyKey = "active-order-key",
                GatewayOrderId = "order_test_001",
                ExpiresAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(30)
            });

            var capturedBill = await db.Bills.SingleAsync(b => b.MeterId == _capturedMeterId);
            db.PaymentTransactions.Add(new PaymentTransaction
            {
                BillId = capturedBill.BillId,
                UserId = _consumerId,
                Provider = "Razorpay",
                Amount = capturedBill.TotalAmount,
                AmountMinorUnits = (long)(capturedBill.TotalAmount * 100m),
                ReservedAmount = capturedBill.TotalAmount,
                Currency = "INR",
                Status = "CapturedUnapplied",
                IdempotencyKey = "captured-order-key",
                GatewayOrderId = "order_test_002",
                GatewayPaymentId = "pay_test_002"
            });

            await db.SaveChangesAsync();
        }

        // 3. On due date Dec 12, 2026 23:59 IST (2026-12-12T18:29:00Z): Nov bills due Dec 12 must NOT become overdue!
        // Only the historical Oct fixed bill (due Nov 12) is overdue.
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 12, 18, 29, 0, TimeSpan.Zero));
        using var overdueService = new OverdueBillHostedService(scopeFactory, options, NullLogger<OverdueBillHostedService>.Instance);
        var transitionedOnDueDate = await overdueService.RunOnceAsync(CancellationToken.None);
        Assert.Equal(1, transitionedOnDueDate);

        using (var checkScope = _serviceProvider.CreateScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var novSlab = await db.Bills.SingleAsync(b => b.MeterId == _slab256MeterId && b.BillingMonth == new DateOnly(2026, 11, 1));
            Assert.Equal("Pending", novSlab.Status);
            Assert.Equal(0.00m, novSlab.LateFee);
            Assert.Equal(1276.80m, novSlab.TotalAmount);

            var octFixedBill = await db.Bills.SingleAsync(b => b.MeterId == _fixedMeterId && b.BillingMonth == new DateOnly(2026, 10, 1));
            Assert.Equal("Overdue", octFixedBill.Status);
            Assert.Equal(25.00m, octFixedBill.LateFee);
            Assert.Equal(525.00m, octFixedBill.TotalAmount); // 100 kWh * 5.00 + 25.00 late fee
        }

        // 4. Advance past Dec 12 IST -> Dec 13, 2026 00:01 IST (2026-12-12T18:31:00Z)
        _timeProvider.SetUtcNow(new DateTimeOffset(2026, 12, 12, 18, 31, 0, TimeSpan.Zero));

        // Concurrent overdue execution must apply late fee exactly once
        var overdueTasks = await Task.WhenAll(
            Task.Run(async () =>
            {
                using var s = _serviceProvider.CreateScope();
                return await s.ServiceProvider.GetRequiredService<IBillingService>().ProcessOverdueBillsAsync();
            }),
            Task.Run(async () =>
            {
                using var s = _serviceProvider.CreateScope();
                return await s.ServiceProvider.GetRequiredService<IBillingService>().ProcessOverdueBillsAsync();
            }));

        // Eligible Nov unpaid/uncaptured bills: _slab256MeterId, _fixedMeterId, _reservedMeterId => 3 bills
        Assert.Equal(3, overdueTasks.Sum());

        // Repeat overdue execution returns 0
        Assert.Equal(0, await overdueService.RunOnceAsync(CancellationToken.None));

        using (var finalScope = _serviceProvider.CreateScope())
        {
            var db = finalScope.ServiceProvider.GetRequiredService<MdmsDbContext>();

            var slabBill = await db.Bills.SingleAsync(b => b.MeterId == _slab256MeterId && b.BillingMonth == new DateOnly(2026, 11, 1));
            Assert.Equal("Overdue", slabBill.Status);
            Assert.Equal(25.00m, slabBill.LateFee);
            Assert.Equal(1301.80m, slabBill.TotalAmount);
            Assert.NotNull(slabBill.LateFeeAppliedAtUtc);

            // Exactly 1 BillOverdue event and 1 Billing.ProcessOverdue audit for slabBill
            Assert.Single(await db.BusinessEvents.Where(e => e.EventId == $"bill-overdue:{slabBill.BillId}").ToListAsync());
            var audit = await db.AuditLogs.SingleAsync(a => a.Action == "Billing.ProcessOverdue" && a.Resource == $"Bill:{slabBill.BillId}");
            Assert.Null(audit.UserId);

            // Paid bill remains Paid with 0 late fee
            var paidBill = await db.Bills.SingleAsync(b => b.MeterId == _paidMeterId);
            Assert.Equal("Paid", paidBill.Status);
            Assert.Equal(0.00m, paidBill.LateFee);

            // CapturedUnapplied bill remains Pending (protected from overdue fee)
            var capturedBill = await db.Bills.SingleAsync(b => b.MeterId == _capturedMeterId);
            Assert.Equal("Pending", capturedBill.Status);
            Assert.Equal(0.00m, capturedBill.LateFee);

            // Active reservation on _reservedMeterId was expired due to amount change
            var reservedBill = await db.Bills.SingleAsync(b => b.MeterId == _reservedMeterId);
            Assert.Equal("Overdue", reservedBill.Status);
            var reservation = await db.PaymentTransactions.SingleAsync(p => p.BillId == reservedBill.BillId);
            Assert.Equal("Expired", reservation.Status);
            Assert.Equal("bill_amount_updated", reservation.FailureCode);
        }

        // 5. Verify graceful start/stop of hosted services
        await monthlyService.StartAsync(CancellationToken.None);
        await overdueService.StartAsync(CancellationToken.None);
        await monthlyService.StopAsync(CancellationToken.None);
        await overdueService.StopAsync(CancellationToken.None);
    }

    private async Task SeedTestDataAsync(MdmsDbContext dbContext)
    {
        dbContext.EnterpriseSettings.Add(new EnterpriseSetting
        {
            TimeZone = "Asia/Kolkata",
            Currency = "INR",
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            DateFormat = "dd/MM/yyyy"
        });

        var zone = new Zone { ZoneName = "M063 Zone", Location = "Test", Pincode = "575001", Status = "Active" };
        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync();
        _zoneId = zone.ZoneId;

        var consumer = new User
        {
            UserName = "m063.consumer@test.local",
            NormalizedUserName = "M063.CONSUMER@TEST.LOCAL",
            Email = "m063.consumer@test.local",
            NormalizedEmail = "M063.CONSUMER@TEST.LOCAL",
            FullName = "M063 Consumer",
            Status = "Active",
            ZoneId = _zoneId,
            SecurityStamp = Guid.NewGuid().ToString("N")
        };
        dbContext.Users.Add(consumer);
        await dbContext.SaveChangesAsync();
        _consumerId = consumer.Id;

        var meters = new[]
        {
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M063-256", Status = "Active" },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M063-FIX", Status = "Active" },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M063-PAID", Status = "Active" },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M063-RESV", Status = "Active" },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M063-CAPT", Status = "Active" }
        };
        dbContext.Meters.AddRange(meters);
        await dbContext.SaveChangesAsync();

        _slab256MeterId = meters[0].MeterId;
        _fixedMeterId = meters[1].MeterId;
        _paidMeterId = meters[2].MeterId;
        _reservedMeterId = meters[3].MeterId;
        _capturedMeterId = meters[4].MeterId;

        dbContext.MeterReadings.AddRange(
            // Older Sep 2026 reading (must NOT be auto-generated by bounded catch-up)
            new MeterReading { MeterId = _slab256MeterId, ReadingTime = new DateTime(2026, 9, 10, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 500m, Consumption = 20m, Source = "SmartMeter" },
            // Oct 2026 reading for _fixedMeterId (for historical overdue test)
            new MeterReading { MeterId = _fixedMeterId, ReadingTime = new DateTime(2026, 10, 10, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 100m, Consumption = 100m, Source = "SmartMeter" },
            // Nov 2026 readings
            new MeterReading { MeterId = _slab256MeterId, ReadingTime = new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 756m, Consumption = 256m, Source = "SmartMeter" },
            new MeterReading { MeterId = _fixedMeterId, ReadingTime = new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 150m, Consumption = 50m, Source = "SmartMeter" },
            new MeterReading { MeterId = _paidMeterId, ReadingTime = new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 200m, Consumption = 60m, Source = "SmartMeter" },
            new MeterReading { MeterId = _reservedMeterId, ReadingTime = new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 300m, Consumption = 80m, Source = "SmartMeter" },
            new MeterReading { MeterId = _capturedMeterId, ReadingTime = new DateTime(2026, 11, 15, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 400m, Consumption = 90m, Source = "SmartMeter" }
        );

        await dbContext.SaveChangesAsync();
    }

    private static string ResolveBaseConnectionString()
    {
        var env = Environment.GetEnvironmentVariable("MDMS_TEST_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env;
        }

        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .Build();

        return config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No PostgreSQL connection string found for integration tests.");
    }

    private static async Task DropDatabaseIfExistsAsync(string connectionString, string databaseName)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        try
        {
            var adminBuilder = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" };
            await using var conn = new NpgsqlConnection(adminBuilder.ConnectionString);
            await conn.OpenAsync();

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT pg_terminate_backend(pid)
                FROM pg_stat_activity
                WHERE datname = '{databaseName}' AND pid <> pg_backend_pid();
                DROP DATABASE IF EXISTS "{databaseName}";
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void SetUtcNow(DateTimeOffset utcNow) => _now = utcNow;
    }
}
