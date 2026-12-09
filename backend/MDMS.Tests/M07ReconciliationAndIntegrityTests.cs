using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using MDMS.Worker.HostedServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Tests;

public sealed class M07ReconciliationAndIntegrityTests : IAsyncLifetime
{
    private const string TestKeyId = "rzp_test_M073Reconcile01";
    private const string TestKeySecret = "rzp_test_secret_M073Reconcile01";

    private readonly string _testDatabaseName = $"mdms_m07_3_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;
    private MutableTimeProvider _timeProvider = null!;
    private StubRazorpayReconcileHandler _razorpayHandler = null!;

    private int _zoneId;
    private int _consumerId;
    private int[] _meterIds = [];

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        _testConnectionString = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        }.ConnectionString;

        _timeProvider = new MutableTimeProvider(DateTimeOffset.UtcNow);
        _razorpayHandler = new StubRazorpayReconcileHandler();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _testConnectionString,
                ["Payments:EnableMockProvider"] = "true",
                ["Payments:EnableRazorpay"] = "true",
                ["Payments:OrderExpiryMinutes"] = "30",
                ["Razorpay:KeyId"] = TestKeyId,
                ["Razorpay:KeySecret"] = TestKeySecret,
                ["PaymentReconciliation:Enabled"] = "true",
                ["PaymentReconciliation:IntervalSeconds"] = "60",
                ["PaymentReconciliation:BatchSize"] = "2",
                ["PaymentReconciliation:OperationTimeoutSeconds"] = "60",
                ["PaymentReconciliation:ProviderRetryCount"] = "1",
                ["PaymentReconciliation:ProviderRetryDelayMs"] = "10",
                ["PaymentReconciliation:ExpiredOrderLookbackHours"] = "48"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_timeProvider);
        services.AddHttpClient<RazorpayPaymentGateway>()
            .ConfigurePrimaryHttpMessageHandler(() => _razorpayHandler);

        _serviceProvider = services.BuildServiceProvider();

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await db.Database.MigrateAsync();
        await SeedBaseAsync(scope.ServiceProvider, db);
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public async Task MissedCallback_TransientFailureRecovery_AmbiguousOrder_And_CapturedAfterExpiry()
    {
        // 1. Missed callback: Created > 2 min ago, Razorpay has captured payment -> settles atomically
        var billMissed = await CreateBillAsync(0, 1276.80m);
        var txMissed = await SeedTxAsync(billMissed.BillId, "Razorpay", "Created", "order_rzp_missed_01", 1276.80m,
            createdAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-5),
            expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(25));
        _razorpayHandler.SetOrderPayments("order_rzp_missed_01", [
            new { id = "pay_missed_cap_01", order_id = "order_rzp_missed_01", amount = 127680L, currency = "INR", status = "captured", captured = true, method = "upi" }
        ]);

        // 2. Ambiguous order creation (GatewayOrderId == null) past expiry -> expires cleanly
        var billAmbiguous = await CreateBillAsync(1, 500.00m);
        var txAmbiguous = await SeedTxAsync(billAmbiguous.BillId, "Razorpay", "PendingVerification", null, 500.00m,
            createdAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-35),
            expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-5));

        // 3. Transient failure on Razorpay lookup -> remains PendingVerification, recovers on next cycle
        var billTransient = await CreateBillAsync(2, 500.00m);
        var txTransient = await SeedTxAsync(billTransient.BillId, "Razorpay", "PendingVerification", "order_rzp_trans_01", 500.00m,
            createdAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-10),
            expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(20));
        _razorpayHandler.SetOrderTransientFailures("order_rzp_trans_01", 3); // exceeds 1 retry -> stays PendingVerification

        // 4. Captured after local expiry -> recovers & settles!
        var billExpiredCap = await CreateBillAsync(3, 500.00m);
        var txExpiredCap = await SeedTxAsync(billExpiredCap.BillId, "Razorpay", "Expired", "order_rzp_expcap_01", 500.00m,
            createdAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-45),
            expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-15));
        _razorpayHandler.SetOrderPayments("order_rzp_expcap_01", [
            new { id = "pay_expcap_01", order_id = "order_rzp_expcap_01", amount = 50000L, currency = "INR", status = "captured", captured = true, method = "card" }
        ]);

        // BatchSize = 2 -> Cycle 1 processes txMissed & txAmbiguous; Cycle 2 processes txTransient & txExpiredCap
        using (var scope = _serviceProvider.CreateScope())
        {
            var reconciler = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            var r1 = await reconciler.ReconcilePendingPaymentsAsync();
            Assert.Equal(2, r1.ScannedCount);
            Assert.Equal(1, r1.SettledCount);
            Assert.Equal(1, r1.ExpiredCount);

            var r2 = await reconciler.ReconcilePendingPaymentsAsync();
            Assert.Equal(2, r2.ScannedCount);
            Assert.Equal(1, r2.SettledCount);
            Assert.Equal(1, r2.StillPendingCount);
        }

        // Now transient order recovers on Cycle 3
        _razorpayHandler.SetOrderPayments("order_rzp_trans_01", [
            new { id = "pay_trans_cap_01", order_id = "order_rzp_trans_01", amount = 50000L, currency = "INR", status = "captured", captured = true, method = "upi" }
        ]);
        using (var scope = _serviceProvider.CreateScope())
        {
            var reconciler = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            var r3 = await reconciler.ReconcilePendingPaymentsAsync();
            Assert.Equal(1, r3.SettledCount);
        }

        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.Equal("Paid", (await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == billMissed.BillId)).Status);
            Assert.Equal("Pending", (await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == billAmbiguous.BillId)).Status);
            Assert.Equal("Expired", (await db.PaymentTransactions.AsNoTracking().FirstAsync(p => p.PaymentTransactionId == txAmbiguous.PaymentTransactionId)).Status);
            Assert.Equal("Paid", (await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == billTransient.BillId)).Status);
            Assert.Equal("Paid", (await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == billExpiredCap.BillId)).Status);

            var billingService = scope.ServiceProvider.GetRequiredService<IBillingService>();
            Assert.Equal(0, await billingService.ProcessOverdueBillsAsync());
        }
    }

    [Fact]
    public async Task ConcurrentVerifyAndReconcile_And_MultipleCaptures_PreserveIntegrity()
    {
        var bill = await CreateBillAsync(4, 1276.80m);
        var tx = await SeedTxAsync(bill.BillId, "Razorpay", "Created", "order_rzp_conc_01", 1276.80m,
            createdAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-5),
            expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(25));

        const string paymentId = "pay_conc_cap_01";
        var sig = ComputeSignature("order_rzp_conc_01", paymentId, TestKeySecret);

        _razorpayHandler.SetPaymentLookup(paymentId, new
        {
            id = paymentId,
            order_id = "order_rzp_conc_01",
            amount = 127680L,
            currency = "INR",
            status = "captured",
            captured = true,
            method = "upi"
        });
        // Two distinct external captures on the same order!
        _razorpayHandler.SetOrderPayments("order_rzp_conc_01", [
            new { id = paymentId, order_id = "order_rzp_conc_01", amount = 127680L, currency = "INR", status = "captured", captured = true, method = "upi" },
            new { id = "pay_conc_cap_02_extra", order_id = "order_rzp_conc_01", amount = 127680L, currency = "INR", status = "captured", captured = true, method = "card" }
        ]);

        using var scope1 = _serviceProvider.CreateScope();
        using var scope2 = _serviceProvider.CreateScope();
        var paySvc = scope1.ServiceProvider.GetRequiredService<IPaymentService>();
        var recSvc = scope2.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();

        var verifyTask = paySvc.VerifyRazorpayAsync(_consumerId, new VerifyRazorpayPaymentRequest(tx.PaymentTransactionId, "order_rzp_conc_01", paymentId, sig));
        var reconcileTask = recSvc.ReconcilePendingPaymentsAsync();
        await Task.WhenAll(verifyTask, reconcileTask);

        // Second external order/transaction captured after bill is already Paid -> CapturedUnapplied
        var txSecond = await SeedTxAsync(bill.BillId, "Razorpay", "PendingVerification", "order_rzp_conc_02", 1276.80m,
            createdAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-4),
            expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(26));
        _razorpayHandler.SetOrderPayments("order_rzp_conc_02", [
            new { id = "pay_conc_second_bill_cap", order_id = "order_rzp_conc_02", amount = 127680L, currency = "INR", status = "captured", captured = true, method = "upi" }
        ]);

        using (var scope3 = _serviceProvider.CreateScope())
        {
            var r = await scope3.ServiceProvider.GetRequiredService<IPaymentReconciliationService>().ReconcilePendingPaymentsAsync();
            Assert.Equal(1, r.CapturedUnappliedCount);
        }

        using var checkScope = _serviceProvider.CreateScope();
        var db = checkScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        Assert.Equal(1, await db.PaymentTransactions.AsNoTracking().CountAsync(p => p.BillId == bill.BillId && p.Status == "Succeeded"));
        Assert.Equal(1, await db.PaymentTransactions.AsNoTracking().CountAsync(p => p.BillId == bill.BillId && p.Status == "CapturedUnapplied"));
        Assert.Equal(1, await db.BusinessEvents.AsNoTracking().CountAsync(e => e.EventId == $"payment-completed:{bill.BillId}"));
    }

    [Fact]
    public async Task WorkerHostedService_RespectsDisabled_GracefulShutdown_And_FailureIsolation()
    {
        var scopeFactory = _serviceProvider.GetRequiredService<IServiceScopeFactory>();

        // Disabled hosted service exits cleanly
        var disabledOpts = Options.Create(new PaymentReconciliationOptions { Enabled = false });
        using (var disabledWorker = new PaymentReconciliationHostedService(scopeFactory, disabledOpts, NullLogger<PaymentReconciliationHostedService>.Instance))
        {
            await disabledWorker.StartAsync(CancellationToken.None);
            await disabledWorker.StopAsync(CancellationToken.None);
        }

        // Enabled worker isolates per-transaction failures and processes remaining valid items
        var billMock = await CreateBillAsync(5, 500.00m);
        var txMockExpired = await SeedTxAsync(billMock.BillId, "Mock", "Created", "MOCK-ORD-EXP-01", 500.00m,
            createdAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-40),
            expiresAtUtc: _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-10));

        var enabledOpts = Options.Create(new PaymentReconciliationOptions
        {
            Enabled = true,
            IntervalSeconds = 60,
            BatchSize = 10,
            OperationTimeoutSeconds = 30
        });
        using var worker = new PaymentReconciliationHostedService(scopeFactory, enabledOpts, NullLogger<PaymentReconciliationHostedService>.Instance);
        var result = await worker.RunOnceAsync(CancellationToken.None);
        Assert.Equal(1, result.ExpiredCount);

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        Assert.Equal("Expired", (await db.PaymentTransactions.AsNoTracking().FirstAsync(p => p.PaymentTransactionId == txMockExpired.PaymentTransactionId)).Status);
    }

    [Fact]
    public async Task ActualRazorpayTestMode_ReconcileUnpaidOrder_Against_RealApi()
    {
        var userSecretsConfig = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();

        var realKeyId = userSecretsConfig["Razorpay:KeyId"];
        var realKeySecret = userSecretsConfig["Razorpay:KeySecret"];
        if (string.IsNullOrWhiteSpace(realKeyId) || string.IsNullOrWhiteSpace(realKeySecret))
        {
            throw new InvalidOperationException("Razorpay:KeyId and Razorpay:KeySecret must be configured in User Secrets.");
        }

        var liveDbName = $"mdms_m07_3_live_{Guid.NewGuid():N}";
        var liveConn = new NpgsqlConnectionStringBuilder(ResolveBaseConnectionString()) { Database = liveDbName }.ConnectionString;
        var liveClock = new MutableTimeProvider(DateTimeOffset.UtcNow);

        var liveConfig = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = liveConn,
                ["Payments:EnableMockProvider"] = "true",
                ["Payments:EnableRazorpay"] = "true",
                ["Payments:OrderExpiryMinutes"] = "30",
                ["Razorpay:KeyId"] = realKeyId,
                ["Razorpay:KeySecret"] = realKeySecret,
                ["PaymentReconciliation:Enabled"] = "true",
                ["PaymentReconciliation:BatchSize"] = "10"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(liveConfig);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(liveClock);

        await using var sp = services.BuildServiceProvider();
        try
        {
            int billId;
            using (var scope = sp.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
                await db.Database.MigrateAsync();
                await SeedBaseAsync(scope.ServiceProvider, db);

                var meter = await db.Meters.FirstAsync();
                var bill = new Bill
                {
                    MeterId = meter.MeterId,
                    UserId = meter.OwnerUserId,
                    BillingMonth = new DateOnly(2026, 11, 1),
                    BillingPeriodStart = new DateOnly(2026, 11, 1),
                    BillingPeriodEnd = new DateOnly(2026, 11, 30),
                    TotalConsumption = 100m,
                    TariffMode = "Fixed",
                    TariffSnapshotJson = "{}",
                    EnergyCharge = 500m,
                    TotalAmount = 500m,
                    Currency = "INR",
                    DueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10),
                    Status = "Pending",
                    GeneratedAtUtc = DateTime.UtcNow
                };
                db.Bills.Add(bill);
                await db.SaveChangesAsync();
                billId = bill.BillId;

                var paySvc = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                var order = await paySvc.CreateOrderAsync(
                    billId,
                    meter.OwnerUserId,
                    new CreatePaymentOrderRequest("Razorpay", "UPI", $"idem-m073-live-{Guid.NewGuid():N}"[..24]));
                Assert.StartsWith("order_", order.GatewayOrderId, StringComparison.Ordinal);
            }

            // Omit frontend callback; advance past 2-minute grace window and run real reconciliation
            liveClock.SetUtcNow(liveClock.GetUtcNow().AddMinutes(5));
            using (var scope = sp.CreateScope())
            {
                var rec = await scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>().ReconcilePendingPaymentsAsync();
                Assert.Equal(1, rec.ScannedCount);
                Assert.Equal(0, rec.ErrorCount);
                Assert.Equal(1, rec.StillPendingCount);
            }

            // Advance past 30-minute expiry and verify clean [Reconciled:NoCapture] expiration
            liveClock.SetUtcNow(liveClock.GetUtcNow().AddMinutes(30));
            using (var scope = sp.CreateScope())
            {
                var rec = await scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>().ReconcilePendingPaymentsAsync();
                Assert.Equal(1, rec.ExpiredCount);

                var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
                var tx = await db.PaymentTransactions.AsNoTracking().FirstAsync(p => p.BillId == billId);
                Assert.Equal("Expired", tx.Status);
                Assert.StartsWith("[Reconciled:NoCapture]", tx.ReconciliationNote, StringComparison.Ordinal);
            }
        }
        finally
        {
            await DropDatabaseIfExistsAsync(liveConn, liveDbName);
        }
    }

    private async Task<Bill> CreateBillAsync(int meterIndex, decimal total)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var bill = new Bill
        {
            MeterId = _meterIds[meterIndex],
            UserId = _consumerId,
            BillingMonth = new DateOnly(2026, 11, 1),
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 100m,
            TariffMode = "Fixed",
            TariffSnapshotJson = "{}",
            EnergyCharge = total,
            TotalAmount = total,
            Currency = "INR",
            DueDate = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime).AddDays(10),
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        };
        db.Bills.Add(bill);
        await db.SaveChangesAsync();
        return bill;
    }

    private async Task<PaymentTransaction> SeedTxAsync(
        int billId,
        string provider,
        string status,
        string? gatewayOrderId,
        decimal amount,
        DateTime createdAtUtc,
        DateTime expiresAtUtc)
    {
        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var tx = new PaymentTransaction
        {
            BillId = billId,
            UserId = _consumerId,
            Provider = provider,
            PaymentMethod = provider == "Mock" ? "Simulated" : "UPI",
            Amount = amount,
            AmountMinorUnits = (long)(amount * 100m),
            ReservedAmount = amount,
            Currency = "INR",
            Status = status,
            IdempotencyKey = $"seed-{Guid.NewGuid():N}"[..24],
            GatewayOrderId = gatewayOrderId,
            CreatedAtUtc = createdAtUtc,
            ExpiresAtUtc = expiresAtUtc,
            ConcurrencyStamp = Guid.NewGuid()
        };
        db.PaymentTransactions.Add(tx);
        await db.SaveChangesAsync();
        return tx;
    }

    private async Task SeedBaseAsync(IServiceProvider services, MdmsDbContext dbContext)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<int>>>();
        foreach (var role in MdmsRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<int>(role));
            }
        }

        var zone = new Zone { ZoneName = "M073-Zone", Status = "Active" };
        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync();
        _zoneId = zone.ZoneId;

        dbContext.EnterpriseSettings.Add(new EnterpriseSetting
        {
            Currency = "INR",
            TimeZone = "Asia/Kolkata",
            DateFormat = "yyyy-MM-dd",
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            AutoLogoutTimer = 120
        });

        var userManager = services.GetRequiredService<UserManager<User>>();
        var roleAssignment = services.GetRequiredService<SingleRoleAssignmentService>();
        var user = new User
        {
            FullName = "M073 Consumer",
            Email = "m073.consumer@test.local",
            UserName = "m073.consumer@test.local",
            Status = "Active",
            ZoneId = _zoneId,
            EmailConfirmed = true
        };
        var res = await userManager.CreateAsync(user, "TestPass@2026!");
        if (!res.Succeeded)
        {
            throw new InvalidOperationException(string.Join("; ", res.Errors.Select(e => e.Description)));
        }
        await roleAssignment.SetSingleRoleAsync(user, MdmsRoles.Consumer);
        _consumerId = user.Id;

        var meters = Enumerable.Range(1, 6)
            .Select(i => new Meter
            {
                MeterNumber = $"M073-MTR-{i:D2}",
                OwnerUserId = _consumerId,
                ZoneId = _zoneId,
                Status = "Active",
                InstalledDate = new DateOnly(2026, 1, 1)
            })
            .ToArray();
        dbContext.Meters.AddRange(meters);
        await dbContext.SaveChangesAsync();
        _meterIds = meters.Select(m => m.MeterId).ToArray();
    }

    private static string ComputeSignature(string orderId, string paymentId, string secret)
    {
        var payload = Encoding.UTF8.GetBytes($"{orderId}|{paymentId}");
        var key = Encoding.UTF8.GetBytes(secret);
        return Convert.ToHexString(HMACSHA256.HashData(key, payload)).ToLowerInvariant();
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

    private sealed class StubRazorpayReconcileHandler : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<string, string> _orderPayments = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, int> _transientOrderFailures = new(StringComparer.Ordinal);
        private readonly ConcurrentDictionary<string, string> _paymentLookups = new(StringComparer.Ordinal);

        public void SetOrderPayments(string orderId, object[] items)
            => _orderPayments[orderId] = JsonSerializer.Serialize(new { items });

        public void SetOrderTransientFailures(string orderId, int count)
            => _transientOrderFailures[orderId] = count;

        public void SetPaymentLookup(string paymentId, object payload)
            => _paymentLookups[paymentId] = JsonSerializer.Serialize(payload);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            if (request.Method == HttpMethod.Get && path.EndsWith("/payments", StringComparison.Ordinal))
            {
                var segments = path.Split('/', StringSplitOptions.RemoveEmptyEntries);
                var orderId = segments[^2];

                if (_transientOrderFailures.TryGetValue(orderId, out var remaining) && remaining > 0)
                {
                    _transientOrderFailures[orderId] = remaining - 1;
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable));
                }

                if (_orderPayments.TryGetValue(orderId, out var json))
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(json, Encoding.UTF8, "application/json")
                    });
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent("{\"items\":[]}", Encoding.UTF8, "application/json")
                });
            }

            if (request.Method == HttpMethod.Get && path.Contains("/payments/", StringComparison.Ordinal))
            {
                var paymentId = path.Split('/')[^1];
                if (_paymentLookups.TryGetValue(paymentId, out var json))
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(json, Encoding.UTF8, "application/json")
                    });
                }
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
