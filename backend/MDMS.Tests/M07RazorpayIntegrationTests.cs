using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace MDMS.Tests;

public sealed class M07RazorpayIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private const string TestKeyId = "rzp_test_M072Integration01";
    private const string TestKeySecret = "rzp_test_secret_M072Integration01";

    private readonly string _testDatabaseName = $"mdms_m07_2_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private StubRazorpayHandler _razorpayHandler = null!;
    private WebApplicationFactory<Program> _factory = null!;

    private int _zoneId;
    private int _consumer1Id;
    private int _consumer2Id;
    private int _bill1Id;
    private int _bill2Id;
    private int _bill3Id;
    private int _bill4Id;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        _testConnectionString = builder.ConnectionString;
        _razorpayHandler = new StubRazorpayHandler();

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseEnvironment("Development");
            webBuilder.UseSetting("ConnectionStrings:DefaultConnection", _testConnectionString);
            webBuilder.UseSetting("Jwt:Issuer", "MDMS.API.M072Test");
            webBuilder.UseSetting("Jwt:Audience", "MDMS.Clients.M072Test");
            webBuilder.UseSetting("Jwt:SigningKey", "M07_2_Test_SigningKey_AtLeast32Chars_2026!");
            webBuilder.UseSetting("Jwt:AccessTokenLifetimeMinutes", "60");
            webBuilder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            webBuilder.UseSetting("Payments:EnableMockProvider", "true");
            webBuilder.UseSetting("Payments:EnableRazorpay", "true");
            webBuilder.UseSetting("Payments:OrderExpiryMinutes", "30");
            webBuilder.UseSetting("Razorpay:KeyId", TestKeyId);
            webBuilder.UseSetting("Razorpay:KeySecret", TestKeySecret);
            webBuilder.UseSetting("Razorpay:WebhookSecret", "");

            webBuilder.ConfigureServices(services =>
            {
                services.AddHttpClient<RazorpayPaymentGateway>()
                    .ConfigurePrimaryHttpMessageHandler(() => _razorpayHandler);
            });
        });

        using var scope = _factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await dbContext.Database.MigrateAsync();
        await SeedTestDataAsync(scope.ServiceProvider, dbContext);
    }

    public async Task DisposeAsync()
    {
        await _factory.DisposeAsync();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public async Task Razorpay_Order_Verify_Signature_Status_And_Settlement_Flow()
    {
        using var consumer1Client = await CreateAuthenticatedClientAsync("m072.consumer1@test.local", "TestPass@2026!");
        using var consumer2Client = await CreateAuthenticatedClientAsync("m072.consumer2@test.local", "TestPass@2026!");

        // 1. Create Razorpay order for bill1 (1276.80 INR = 127680 paise)
        _razorpayHandler.EnqueueOrderSuccess("order_rzp_bill1_001");
        var orderResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_bill1Id}/payments/order",
            new CreatePaymentOrderRequest("Razorpay", "UPI", "idem-rzp-bill1-001"));
        Assert.Equal(HttpStatusCode.OK, orderResp.StatusCode);
        var order = await orderResp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);
        Assert.Equal("Razorpay", order.Provider);
        Assert.Equal("order_rzp_bill1_001", order.GatewayOrderId);
        Assert.Equal(TestKeyId, order.RazorpayKeyId);
        Assert.Equal(1276.80m, order.ReservedAmount);
        Assert.Equal(127680L, order.AmountMinorUnits);
        Assert.Equal("INR", order.Currency);
        Assert.Equal(1, _razorpayHandler.CreateOrderCallCount);

        // 2. Idempotent replay reuses existing order without calling Razorpay again
        var replayResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_bill1Id}/payments/order",
            new CreatePaymentOrderRequest("Razorpay", "UPI", "idem-rzp-bill1-001"));
        Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);
        var replay = await replayResp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(replay);
        Assert.Equal(order.PaymentTransactionId, replay.PaymentTransactionId);
        Assert.Equal(TestKeyId, replay.RazorpayKeyId);
        Assert.Equal(1, _razorpayHandler.CreateOrderCallCount);

        // 3. Ownership mismatch on verify -> 403 Forbidden
        var validSig = ComputeSignature("order_rzp_bill1_001", "pay_rzp_bill1_001", TestKeySecret);
        var foreignVerify = await consumer2Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.PaymentTransactionId, "order_rzp_bill1_001", "pay_rzp_bill1_001", validSig));
        Assert.Equal(HttpStatusCode.Forbidden, foreignVerify.StatusCode);

        // 4. Invalid signature -> 400 Bad Request, bill remains unpaid
        var badSigResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.PaymentTransactionId, "order_rzp_bill1_001", "pay_rzp_bill1_001", "bad_signature_hex"));
        Assert.Equal(HttpStatusCode.BadRequest, badSigResp.StatusCode);

        // 5. Order ID mismatch -> 409 Conflict
        var mismatchOrderResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.PaymentTransactionId, "order_other_999", "pay_rzp_bill1_001", validSig));
        Assert.Equal(HttpStatusCode.Conflict, mismatchOrderResp.StatusCode);

        // 6. Authorized but uncaptured payment -> PendingVerification (bill NOT Paid)
        _razorpayHandler.SetPaymentLookup("pay_rzp_bill1_001", new
        {
            id = "pay_rzp_bill1_001",
            order_id = "order_rzp_bill1_001",
            amount = 127680L,
            currency = "INR",
            status = "authorized",
            captured = false,
            method = "upi"
        });
        var authResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.PaymentTransactionId, "order_rzp_bill1_001", "pay_rzp_bill1_001", validSig));
        Assert.Equal(HttpStatusCode.OK, authResp.StatusCode);
        var authResult = await authResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(authResult);
        Assert.Equal("PendingVerification", authResult.Status);

        // 7. Transient 503 during verify -> PendingVerification (bill NOT Paid)
        _razorpayHandler.EnqueueTransientVerifyFailure();
        var transientResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.PaymentTransactionId, "order_rzp_bill1_001", "pay_rzp_bill1_001", validSig));
        Assert.Equal(HttpStatusCode.OK, transientResp.StatusCode);
        var transientResult = await transientResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(transientResult);
        Assert.Equal("PendingVerification", transientResult.Status);

        // 8. Captured payment -> Succeeded + atomic bill Paid + ReceiptNumber + PaymentCompleted event
        _razorpayHandler.SetPaymentLookup("pay_rzp_bill1_001", new
        {
            id = "pay_rzp_bill1_001",
            order_id = "order_rzp_bill1_001",
            amount = 127680L,
            currency = "INR",
            status = "captured",
            captured = true,
            method = "upi"
        });
        var captureResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.PaymentTransactionId, "order_rzp_bill1_001", "pay_rzp_bill1_001", validSig));
        Assert.Equal(HttpStatusCode.OK, captureResp.StatusCode);
        var captureResult = await captureResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(captureResult);
        Assert.Equal("Succeeded", captureResult.Status);
        Assert.Equal("pay_rzp_bill1_001", captureResult.GatewayPaymentId);
        Assert.Equal("UPI", captureResult.PaymentMethod);
        Assert.StartsWith("RCP-", captureResult.ReceiptNumber, StringComparison.Ordinal);

        // 9. Duplicate verify is idempotent and does not duplicate events
        var dupVerifyResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(order.PaymentTransactionId, "order_rzp_bill1_001", "pay_rzp_bill1_001", validSig));
        Assert.Equal(HttpStatusCode.OK, dupVerifyResp.StatusCode);
        var dupVerifyResult = await dupVerifyResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(dupVerifyResult);
        Assert.Equal("Succeeded", dupVerifyResult.Status);
        Assert.Equal(captureResult.ReceiptNumber, dupVerifyResult.ReceiptNumber);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var settledBill = await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == _bill1Id);
        Assert.Equal("Paid", settledBill.Status);
        Assert.NotNull(settledBill.PaidOn);
        Assert.Equal(1, await db.BusinessEvents.AsNoTracking().CountAsync(e => e.EventId == $"payment-completed:{_bill1Id}"));
    }

    [Fact]
    public async Task Razorpay_AmbiguousTimeout_AmountMismatch_And_CapturedUnapplied_Preservation()
    {
        using var consumer1Client = await CreateAuthenticatedClientAsync("m072.consumer1@test.local", "TestPass@2026!");

        // 1. Ambiguous timeout on CreateOrder leaves reservation in PendingVerification (not Failed)
        _razorpayHandler.EnqueueTimeoutOnOrder();
        var timeoutResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_bill2Id}/payments/order",
            new CreatePaymentOrderRequest("Razorpay", "Card", "idem-rzp-bill2-timeout"));
        Assert.Equal(HttpStatusCode.BadGateway, timeoutResp.StatusCode);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var pendingTx = await db.PaymentTransactions.AsNoTracking()
                .FirstAsync(p => p.BillId == _bill2Id && p.IdempotencyKey == "idem-rzp-bill2-timeout");
            Assert.Equal("PendingVerification", pendingTx.Status);
            Assert.NotNull(pendingTx.ReconciliationNote);
        }

        // Second key is blocked while PendingVerification reservation is active
        var blockedSecondResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_bill2Id}/payments/order",
            new CreatePaymentOrderRequest("Razorpay", "Card", "idem-rzp-bill2-second"));
        Assert.Equal(HttpStatusCode.Conflict, blockedSecondResp.StatusCode);

        // 2. Razorpay amount mismatch during verify -> 409 Conflict, bill remains unpaid
        _razorpayHandler.EnqueueOrderSuccess("order_rzp_bill3_001");
        var bill3OrderResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_bill3Id}/payments/order",
            new CreatePaymentOrderRequest("Razorpay", "NetBanking", "idem-rzp-bill3-001"));
        Assert.Equal(HttpStatusCode.OK, bill3OrderResp.StatusCode);
        var bill3Order = await bill3OrderResp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(bill3Order);

        var sig3 = ComputeSignature("order_rzp_bill3_001", "pay_rzp_bill3_short", TestKeySecret);
        _razorpayHandler.SetPaymentLookup("pay_rzp_bill3_short", new
        {
            id = "pay_rzp_bill3_short",
            order_id = "order_rzp_bill3_001",
            amount = 100L, // tampered / mismatched minor units
            currency = "INR",
            status = "captured",
            captured = true,
            method = "netbanking"
        });
        var mismatchResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(bill3Order.PaymentTransactionId, "order_rzp_bill3_001", "pay_rzp_bill3_short", sig3));
        Assert.Equal(HttpStatusCode.Conflict, mismatchResp.StatusCode);

        // 3. Captured-but-unapplied preservation when bill amount increases (e.g. overdue late fee) after order creation
        _razorpayHandler.EnqueueOrderSuccess("order_rzp_bill4_001");
        var bill4OrderResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_bill4Id}/payments/order",
            new CreatePaymentOrderRequest("Razorpay", "UPI", "idem-rzp-bill4-001"));
        Assert.Equal(HttpStatusCode.OK, bill4OrderResp.StatusCode);
        var bill4Order = await bill4OrderResp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(bill4Order);

        // Simulate bill4 becoming Overdue (+25 INR) while consumer was in checkout
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var bill4 = await db.Bills.FirstAsync(b => b.BillId == _bill4Id);
            bill4.Status = "Overdue";
            bill4.LateFee = 25.00m;
            bill4.TotalAmount = 525.00m;
            bill4.LateFeeAppliedAtUtc = DateTime.UtcNow;
            bill4.ConcurrencyStamp = Guid.NewGuid();
            await db.SaveChangesAsync();
        }

        var sig4 = ComputeSignature("order_rzp_bill4_001", "pay_rzp_bill4_cap", TestKeySecret);
        _razorpayHandler.SetPaymentLookup("pay_rzp_bill4_cap", new
        {
            id = "pay_rzp_bill4_cap",
            order_id = "order_rzp_bill4_001",
            amount = 50000L, // matches original order
            currency = "INR",
            status = "captured",
            captured = true,
            method = "upi"
        });

        var capUnappliedResp = await consumer1Client.PostAsJsonAsync(
            "/api/payments/razorpay/verify",
            new VerifyRazorpayPaymentRequest(bill4Order.PaymentTransactionId, "order_rzp_bill4_001", "pay_rzp_bill4_cap", sig4));
        Assert.Equal(HttpStatusCode.OK, capUnappliedResp.StatusCode);
        var capUnappliedResult = await capUnappliedResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(capUnappliedResult);
        Assert.Equal("CapturedUnapplied", capUnappliedResult.Status);
        Assert.Equal("pay_rzp_bill4_cap", capUnappliedResult.GatewayPaymentId);

        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var bill4After = await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == _bill4Id);
            Assert.Equal("Overdue", bill4After.Status);
            var tx4 = await db.PaymentTransactions.AsNoTracking().FirstAsync(p => p.PaymentTransactionId == bill4Order.PaymentTransactionId);
            Assert.Equal("CapturedUnapplied", tx4.Status);
            Assert.NotNull(tx4.ReconciliationNote);
        }
    }

    [Fact]
    public async Task ActualRazorpayTestMode_OrderCreation_Against_RealApi()
    {
        var userSecretsConfig = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .AddEnvironmentVariables()
            .Build();

        var realKeyId = userSecretsConfig["Razorpay:KeyId"];
        var realKeySecret = userSecretsConfig["Razorpay:KeySecret"];

        if (string.IsNullOrWhiteSpace(realKeyId) || string.IsNullOrWhiteSpace(realKeySecret))
        {
            throw new InvalidOperationException("Razorpay:KeyId and Razorpay:KeySecret must be configured in User Secrets for live Test Mode verification.");
        }

        Assert.StartsWith("rzp_test_", realKeyId.Trim(), StringComparison.Ordinal);

        var liveDbName = $"mdms_m07_2_live_{Guid.NewGuid():N}";
        var liveConn = new NpgsqlConnectionStringBuilder(ResolveBaseConnectionString()) { Database = liveDbName }.ConnectionString;

        await using var liveFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseEnvironment("Development");
            webBuilder.UseSetting("ConnectionStrings:DefaultConnection", liveConn);
            webBuilder.UseSetting("Jwt:Issuer", "MDMS.API.M072Live");
            webBuilder.UseSetting("Jwt:Audience", "MDMS.Clients.M072Live");
            webBuilder.UseSetting("Jwt:SigningKey", "M07_2_Live_SigningKey_AtLeast32Chars_2026!");
            webBuilder.UseSetting("Jwt:AccessTokenLifetimeMinutes", "60");
            webBuilder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            webBuilder.UseSetting("Payments:EnableMockProvider", "true");
            webBuilder.UseSetting("Payments:EnableRazorpay", "true");
            webBuilder.UseSetting("Razorpay:KeyId", realKeyId);
            webBuilder.UseSetting("Razorpay:KeySecret", realKeySecret);
            webBuilder.UseSetting("Razorpay:WebhookSecret", "");
        });

        try
        {
            int liveBillId;
            using (var scope = liveFactory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
                await db.Database.MigrateAsync();
                liveBillId = await SeedSingleLiveBillAsync(scope.ServiceProvider, db);
            }

            using var client = await CreateAuthenticatedClientAsync("m072.live@test.local", "TestPass@2026!", liveFactory);
            var resp = await client.PostAsJsonAsync(
                $"/api/bills/{liveBillId}/payments/order",
                new CreatePaymentOrderRequest("Razorpay", "UPI", $"idem-live-{Guid.NewGuid():N}"[..24]));

            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var order = await resp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
            Assert.NotNull(order);
            Assert.Equal("Razorpay", order.Provider);
            Assert.Equal("Created", order.Status);
            Assert.StartsWith("order_", order.GatewayOrderId, StringComparison.Ordinal);
            Assert.StartsWith("rzp_test_", order.RazorpayKeyId, StringComparison.Ordinal);
            Assert.Equal(1276.80m, order.ReservedAmount);
            Assert.Equal(127680L, order.AmountMinorUnits);
            Assert.Equal("INR", order.Currency);

            using (var scope = liveFactory.Services.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
                var persisted = await db.PaymentTransactions.AsNoTracking()
                    .FirstAsync(p => p.PaymentTransactionId == order.PaymentTransactionId);
                Assert.Equal(order.GatewayOrderId, persisted.GatewayOrderId);
                Assert.Equal(127680L, persisted.AmountMinorUnits);
                Assert.Equal("INR", persisted.Currency);
            }
        }
        finally
        {
            await DropDatabaseIfExistsAsync(liveConn, liveDbName);
        }
    }

    private static string ComputeSignature(string orderId, string paymentId, string secret)
    {
        var payload = Encoding.UTF8.GetBytes($"{orderId}|{paymentId}");
        var key = Encoding.UTF8.GetBytes(secret);
        return Convert.ToHexString(HMACSHA256.HashData(key, payload)).ToLowerInvariant();
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(
        string email,
        string password,
        WebApplicationFactory<Program>? customFactory = null)
    {
        var client = (customFactory ?? _factory).CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    private async Task SeedTestDataAsync(IServiceProvider services, MdmsDbContext dbContext)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<int>>>();
        foreach (var role in MdmsRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<int>(role));
            }
        }

        var zone = new Zone { ZoneName = "M072-Zone", Status = "Active" };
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

        async Task<int> CreateUserAsync(string email, string name)
        {
            var user = new User
            {
                FullName = name,
                Email = email,
                UserName = email,
                Status = "Active",
                ZoneId = _zoneId,
                EmailConfirmed = true
            };
            var res = await userManager.CreateAsync(user, "TestPass@2026!");
            Assert.True(res.Succeeded);
            await roleAssignment.SetSingleRoleAsync(user, MdmsRoles.Consumer);
            return user.Id;
        }

        _consumer1Id = await CreateUserAsync("m072.consumer1@test.local", "M072 Consumer 1");
        _consumer2Id = await CreateUserAsync("m072.consumer2@test.local", "M072 Consumer 2");

        var meters = Enumerable.Range(1, 4)
            .Select(i => new Meter
            {
                MeterNumber = $"M072-MTR-{i:D2}",
                OwnerUserId = _consumer1Id,
                ZoneId = _zoneId,
                Status = "Active",
                InstalledDate = new DateOnly(2026, 1, 1)
            })
            .ToArray();
        dbContext.Meters.AddRange(meters);
        await dbContext.SaveChangesAsync();

        var dueDate = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10);
        var month = new DateOnly(2026, 11, 1);

        var bills = new[]
        {
            CreateBill(meters[0].MeterId, _consumer1Id, month, dueDate, 1276.80m),
            CreateBill(meters[1].MeterId, _consumer1Id, month, dueDate, 500.00m),
            CreateBill(meters[2].MeterId, _consumer1Id, month, dueDate, 500.00m),
            CreateBill(meters[3].MeterId, _consumer1Id, month, dueDate, 500.00m)
        };
        dbContext.Bills.AddRange(bills);
        await dbContext.SaveChangesAsync();

        _bill1Id = bills[0].BillId;
        _bill2Id = bills[1].BillId;
        _bill3Id = bills[2].BillId;
        _bill4Id = bills[3].BillId;
    }

    private static async Task<int> SeedSingleLiveBillAsync(IServiceProvider services, MdmsDbContext dbContext)
    {
        var roleManager = services.GetRequiredService<RoleManager<IdentityRole<int>>>();
        foreach (var role in MdmsRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(role))
            {
                await roleManager.CreateAsync(new IdentityRole<int>(role));
            }
        }

        var zone = new Zone { ZoneName = "M072-Live-Zone", Status = "Active" };
        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync();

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
            FullName = "M072 Live Consumer",
            Email = "m072.live@test.local",
            UserName = "m072.live@test.local",
            Status = "Active",
            ZoneId = zone.ZoneId,
            EmailConfirmed = true
        };
        var res = await userManager.CreateAsync(user, "TestPass@2026!");
        Assert.True(res.Succeeded);
        await roleAssignment.SetSingleRoleAsync(user, MdmsRoles.Consumer);

        var meter = new Meter
        {
            MeterNumber = "M072-LIVE-01",
            OwnerUserId = user.Id,
            ZoneId = zone.ZoneId,
            Status = "Active",
            InstalledDate = new DateOnly(2026, 1, 1)
        };
        dbContext.Meters.Add(meter);
        await dbContext.SaveChangesAsync();

        var bill = CreateBill(meter.MeterId, user.Id, new DateOnly(2026, 11, 1), DateOnly.FromDateTime(DateTime.UtcNow).AddDays(10), 1276.80m);
        dbContext.Bills.Add(bill);
        await dbContext.SaveChangesAsync();
        return bill.BillId;
    }

    private static Bill CreateBill(int meterId, int userId, DateOnly month, DateOnly dueDate, decimal total)
        => new()
        {
            MeterId = meterId,
            UserId = userId,
            BillingMonth = month,
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 256.000000m,
            TariffMode = "Slab",
            TariffSnapshotJson = "{}",
            EnergyCharge = total,
            FixedCharge = 0.00m,
            TaxAmount = 0.00m,
            LateFee = 0.00m,
            TotalAmount = total,
            Currency = "INR",
            DueDate = dueDate,
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        };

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

    private sealed class StubRazorpayHandler : HttpMessageHandler
    {
        private readonly ConcurrentQueue<Func<HttpResponseMessage>> _orderResponses = new();
        private readonly ConcurrentQueue<Func<HttpResponseMessage>> _transientVerifyFailures = new();
        private readonly ConcurrentDictionary<string, string> _paymentLookups = new(StringComparer.Ordinal);

        public int CreateOrderCallCount { get; private set; }

        public void EnqueueOrderSuccess(string orderId)
            => _orderResponses.Enqueue(() => new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(JsonSerializer.Serialize(new { id = orderId }), Encoding.UTF8, "application/json")
            });

        public void EnqueueTimeoutOnOrder()
            => _orderResponses.Enqueue(() => throw new TaskCanceledException("Simulated timeout"));

        public void EnqueueTransientVerifyFailure()
            => _transientVerifyFailures.Enqueue(() => new HttpResponseMessage(HttpStatusCode.ServiceUnavailable)
            {
                Content = new StringContent("{\"error\":{\"description\":\"Upstream busy\"}}", Encoding.UTF8, "application/json")
            });

        public void SetPaymentLookup(string paymentId, object payload)
            => _paymentLookups[paymentId] = JsonSerializer.Serialize(payload);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            if (request.Method == HttpMethod.Post && path.EndsWith("/orders", StringComparison.Ordinal))
            {
                CreateOrderCallCount++;
                if (_orderResponses.TryDequeue(out var factory))
                {
                    return Task.FromResult(factory());
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }

            if (request.Method == HttpMethod.Get && path.Contains("/payments/", StringComparison.Ordinal))
            {
                if (_transientVerifyFailures.TryDequeue(out var failureFactory))
                {
                    return Task.FromResult(failureFactory());
                }

                var paymentId = path.Split('/')[^1];
                if (_paymentLookups.TryGetValue(paymentId, out var json))
                {
                    return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                    {
                        Content = new StringContent(json, Encoding.UTF8, "application/json")
                    });
                }

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
