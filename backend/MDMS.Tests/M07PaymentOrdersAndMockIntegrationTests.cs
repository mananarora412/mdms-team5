using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Npgsql;

namespace MDMS.Tests;

public sealed class M07PaymentOrdersAndMockIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _testDatabaseName = $"mdms_m07_1_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private WebApplicationFactory<Program> _factory = null!;
    private MutableTimeProvider _timeProvider = null!;

    private int _zoneId;
    private int _consumer1Id;
    private int _consumer2Id;
    private int _enterpriseAdminId;

    private int _unpaidBillId;
    private int _paidBillId;
    private int _overduePendingBillId;
    private int _invalidCurrencyBillId;
    private int _zeroAmountBillId;
    private int _concurrencyBillId;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        _testConnectionString = builder.ConnectionString;

        _timeProvider = new MutableTimeProvider(DateTimeOffset.UtcNow);

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseEnvironment("Development");
            webBuilder.UseSetting("ConnectionStrings:DefaultConnection", _testConnectionString);
            webBuilder.UseSetting("Jwt:Issuer", "MDMS.API.M07Test");
            webBuilder.UseSetting("Jwt:Audience", "MDMS.Clients.M07Test");
            webBuilder.UseSetting("Jwt:SigningKey", "M07_1_Test_SigningKey_AtLeast32Chars_2026!");
            webBuilder.UseSetting("Jwt:AccessTokenLifetimeMinutes", "60");
            webBuilder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            webBuilder.UseSetting("Payments:EnableMockProvider", "true");
            webBuilder.UseSetting("Payments:EnableRazorpay", "false");
            webBuilder.UseSetting("Payments:OrderExpiryMinutes", "30");

            webBuilder.ConfigureServices(services =>
            {
                services.RemoveAll<TimeProvider>();
                services.AddSingleton<TimeProvider>(_timeProvider);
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
    public async Task Eligibility_Authorization_And_AmountValidation_AreEnforced()
    {
        using var anonClient = _factory.CreateClient();
        var unauthResp = await anonClient.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-unauth-0001"));
        Assert.Equal(HttpStatusCode.Unauthorized, unauthResp.StatusCode);

        using var adminClient = await CreateAuthenticatedClientAsync("m07.admin@test.local", "TestPass@2026!");
        var adminResp = await adminClient.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-admin-0001"));
        Assert.Equal(HttpStatusCode.Forbidden, adminResp.StatusCode);

        using var consumer2Client = await CreateAuthenticatedClientAsync("m07.consumer2@test.local", "TestPass@2026!");
        var foreignResp = await consumer2Client.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-foreign-0001"));
        Assert.Equal(HttpStatusCode.Forbidden, foreignResp.StatusCode);

        using var consumer1Client = await CreateAuthenticatedClientAsync("m07.consumer1@test.local", "TestPass@2026!");

        // Invalid bill ID & missing bill
        var badIdResp = await consumer1Client.PostAsJsonAsync(
            "/api/bills/0/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-badid-0001"));
        Assert.Equal(HttpStatusCode.BadRequest, badIdResp.StatusCode);

        var notFoundResp = await consumer1Client.PostAsJsonAsync(
            "/api/bills/999999/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-missing-0001"));
        Assert.Equal(HttpStatusCode.NotFound, notFoundResp.StatusCode);

        // Already paid bill
        var paidResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_paidBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-paid-00001"));
        Assert.Equal(HttpStatusCode.Conflict, paidResp.StatusCode);

        // Invalid provider & payment method
        var badProviderResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/order",
            new CreatePaymentOrderRequest("Stripe", "Simulated", "idem-provider-01"));
        Assert.Equal(HttpStatusCode.BadRequest, badProviderResp.StatusCode);

        var badMethodResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Crypto", "idem-method-0001"));
        Assert.Equal(HttpStatusCode.BadRequest, badMethodResp.StatusCode);

        // Disabled Razorpay provider (no fallback to Mock)
        var disabledRazorpayResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/order",
            new CreatePaymentOrderRequest("Razorpay", "UPI", "idem-rzp-000001"));
        Assert.Equal(HttpStatusCode.BadRequest, disabledRazorpayResp.StatusCode);

        // Unsupported currency & zero amount bills
        var badCurrencyResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_invalidCurrencyBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-curr-00001"));
        Assert.Equal(HttpStatusCode.BadRequest, badCurrencyResp.StatusCode);

        var zeroAmountResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_zeroAmountBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-zero-00001"));
        Assert.Equal(HttpStatusCode.Conflict, zeroAmountResp.StatusCode);

        // Client-supplied extra amount manipulation is ignored; persisted TotalAmount (1276.80) is used
        using var manipulatedContent = new StringContent(
            """{"provider":"Mock","paymentMethod":"Simulated","idempotencyKey":"idem-tamper-0001","amount":1.00,"amountMinorUnits":100,"currency":"USD"}""",
            Encoding.UTF8,
            "application/json");
        var tamperResp = await consumer1Client.PostAsync($"/api/bills/{_unpaidBillId}/payments/order", manipulatedContent);
        Assert.Equal(HttpStatusCode.OK, tamperResp.StatusCode);
        var order = await tamperResp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(order);
        Assert.Equal(1276.80m, order.ReservedAmount);
        Assert.Equal(127680L, order.AmountMinorUnits);
        Assert.Equal("INR", order.Currency);
    }

    [Fact]
    public async Task EndToEnd_Order_Idempotency_Fail_Cancel_Retry_Settle_And_OverdueProtection()
    {
        using var consumer1Client = await CreateAuthenticatedClientAsync("m07.consumer1@test.local", "TestPass@2026!");
        using var consumer2Client = await CreateAuthenticatedClientAsync("m07.consumer2@test.local", "TestPass@2026!");

        // 1. M06 overdue coordination: Pending bill past DueDate (Dec 12) gets INR 25 late fee -> 1301.80 INR (130180 paise)
        var order1Resp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "UPI", "idem-overdue-attempt-1"));
        Assert.Equal(HttpStatusCode.OK, order1Resp.StatusCode);
        var order1 = await order1Resp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(order1);
        Assert.Equal(1301.80m, order1.ReservedAmount);
        Assert.Equal(130180L, order1.AmountMinorUnits);
        Assert.Equal("INR", order1.Currency);
        Assert.Equal("Mock", order1.Provider);
        Assert.Equal("Created", order1.Status);
        Assert.StartsWith($"MOCK-ORD-{_overduePendingBillId}-", order1.GatewayOrderId, StringComparison.Ordinal);
        Assert.Null(order1.RazorpayKeyId);

        // 2. Same-key idempotent replay returns identical order
        var replayResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "UPI", "idem-overdue-attempt-1"));
        Assert.Equal(HttpStatusCode.OK, replayResp.StatusCode);
        var replay = await replayResp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(replay);
        Assert.Equal(order1.PaymentTransactionId, replay.PaymentTransactionId);
        Assert.Equal(order1.GatewayOrderId, replay.GatewayOrderId);

        // 3. Conflicting idempotency-key reuse (different payment method) -> 409 Conflict
        var conflictKeyResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Card", "idem-overdue-attempt-1"));
        Assert.Equal(HttpStatusCode.Conflict, conflictKeyResp.StatusCode);

        // 4. Different idempotency key while active reservation exists -> 409 Conflict
        var secondActiveResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "UPI", "idem-overdue-attempt-2"));
        Assert.Equal(HttpStatusCode.Conflict, secondActiveResp.StatusCode);

        // 5. Unauthorized transaction execution by Consumer 2 -> 403 Forbidden
        var unauthExecResp = await consumer2Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/mock",
            new ExecuteMockPaymentRequest(order1.PaymentTransactionId, "UPI", "Success"));
        Assert.Equal(HttpStatusCode.Forbidden, unauthExecResp.StatusCode);

        // 6. Execute failed mock payment
        var failResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/mock",
            new ExecuteMockPaymentRequest(order1.PaymentTransactionId, "UPI", "Failure"));
        Assert.Equal(HttpStatusCode.OK, failResp.StatusCode);
        var failResult = await failResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(failResult);
        Assert.Equal("Failed", failResult.Status);
        Assert.Equal("mock_failed", failResult.FailureCode);
        Assert.NotNull(failResult.CompletedAtUtc);

        // Confirm bill remains unpaid (Overdue)
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var billAfterFail = await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == _overduePendingBillId);
            Assert.Equal("Overdue", billAfterFail.Status);
            Assert.Null(billAfterFail.PaidOn);
        }

        // 7. Create second order and cancel it
        var order2Resp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Card", "idem-overdue-attempt-2"));
        Assert.Equal(HttpStatusCode.OK, order2Resp.StatusCode);
        var order2 = await order2Resp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(order2);

        var cancelResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/mock",
            new ExecuteMockPaymentRequest(order2.PaymentTransactionId, "Card", "Cancelled"));
        Assert.Equal(HttpStatusCode.OK, cancelResp.StatusCode);
        var cancelResult = await cancelResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(cancelResult);
        Assert.Equal("Cancelled", cancelResult.Status);
        Assert.Equal("mock_cancelled", cancelResult.FailureCode);

        // 8. Create third order, let it expire by advancing clock > 30 mins, then create fourth order
        var order3Resp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "NetBanking", "idem-overdue-attempt-3"));
        Assert.Equal(HttpStatusCode.OK, order3Resp.StatusCode);
        var order3 = await order3Resp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(order3);

        _timeProvider.SetUtcNow(_timeProvider.GetUtcNow().AddMinutes(31));

        var expiredExecResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/mock",
            new ExecuteMockPaymentRequest(order3.PaymentTransactionId, "NetBanking", "Success"));
        Assert.Equal(HttpStatusCode.Conflict, expiredExecResp.StatusCode);

        // 9. Valid retry after expiry/failure
        var order4Resp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-overdue-attempt-4"));
        Assert.Equal(HttpStatusCode.OK, order4Resp.StatusCode);
        var order4 = await order4Resp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(order4);

        Guid stampBeforePayment;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            stampBeforePayment = await db.Bills.AsNoTracking()
                .Where(b => b.BillId == _overduePendingBillId)
                .Select(b => b.ConcurrencyStamp)
                .FirstAsync();
        }

        // 10. Execute successful mock payment
        var successResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/mock",
            new ExecuteMockPaymentRequest(order4.PaymentTransactionId, "Simulated", "Success"));
        Assert.Equal(HttpStatusCode.OK, successResp.StatusCode);
        var successResult = await successResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(successResult);
        Assert.Equal("Succeeded", successResult.Status);
        Assert.StartsWith($"MOCK-PAY-{order4.PaymentTransactionId:D6}-", successResult.GatewayPaymentId, StringComparison.Ordinal);
        Assert.StartsWith("RCP-2026-", successResult.ReceiptNumber, StringComparison.Ordinal);
        Assert.NotNull(successResult.VerifiedAtUtc);
        Assert.NotNull(successResult.CompletedAtUtc);

        // 11. Repeat execution and verify idempotency (no duplicate events or audit logs)
        var duplicateSuccessResp = await consumer1Client.PostAsJsonAsync(
            $"/api/bills/{_overduePendingBillId}/payments/mock",
            new ExecuteMockPaymentRequest(order4.PaymentTransactionId, "Simulated", "Success"));
        Assert.Equal(HttpStatusCode.OK, duplicateSuccessResp.StatusCode);
        var duplicateSuccess = await duplicateSuccessResp.Content.ReadFromJsonAsync<PaymentResultDto>(JsonOptions);
        Assert.NotNull(duplicateSuccess);
        Assert.Equal(successResult.GatewayPaymentId, duplicateSuccess.GatewayPaymentId);
        Assert.Equal(successResult.ReceiptNumber, duplicateSuccess.ReceiptNumber);

        // 12. Verify persisted bill, concurrency stamp rotation, audit logs, business events, and M06 overdue protection
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var settledBill = await db.Bills.AsNoTracking().FirstAsync(b => b.BillId == _overduePendingBillId);
            Assert.Equal("Paid", settledBill.Status);
            Assert.NotNull(settledBill.PaidOn);
            Assert.NotEqual(stampBeforePayment, settledBill.ConcurrencyStamp);
            Assert.Equal(1168.38m, settledBill.EnergyCharge);
            Assert.Equal(50.00m, settledBill.FixedCharge);
            Assert.Equal(58.42m, settledBill.TaxAmount);
            Assert.Equal(25.00m, settledBill.LateFee);
            Assert.Equal(1301.80m, settledBill.TotalAmount);

            var succeededCount = await db.PaymentTransactions.AsNoTracking()
                .CountAsync(p => p.BillId == _overduePendingBillId && p.Status == "Succeeded");
            Assert.Equal(1, succeededCount);

            var completedEventCount = await db.BusinessEvents.AsNoTracking()
                .CountAsync(e => e.EventId == $"payment-completed:{_overduePendingBillId}");
            Assert.Equal(1, completedEventCount);

            var settledAuditCount = await db.AuditLogs.AsNoTracking()
                .CountAsync(a => a.Action == "Payment.Settled" && a.Resource == $"Bill:{_overduePendingBillId}");
            Assert.Equal(1, settledAuditCount);

            var failedEventCount = await db.BusinessEvents.AsNoTracking()
                .CountAsync(e => e.EventType == "PaymentFailed"
                    && (e.EventId == $"payment-failed:{order1.PaymentTransactionId}"
                        || e.EventId == $"payment-failed:{order2.PaymentTransactionId}"));
            Assert.Equal(2, failedEventCount);

            var billingService = scope.ServiceProvider.GetRequiredService<IBillingService>();
            var overdueProcessed = await billingService.ProcessOverdueBillsAsync();
            Assert.Equal(0, overdueProcessed);
        }
    }

    [Fact]
    public async Task Concurrent_Checkout_And_Settlement_Maintain_Financial_Integrity()
    {
        using var consumer1Client = await CreateAuthenticatedClientAsync("m07.consumer1@test.local", "TestPass@2026!");

        // 1. Concurrent order creation with distinct idempotency keys -> exactly 1 succeeds, others get 409 Conflict
        var tasks = Enumerable.Range(1, 5)
            .Select(i => consumer1Client.PostAsJsonAsync(
                $"/api/bills/{_concurrencyBillId}/payments/order",
                new CreatePaymentOrderRequest("Mock", "UPI", $"idem-concurrent-{i:D2}")))
            .ToArray();

        var responses = await Task.WhenAll(tasks);
        var okResponses = responses.Where(r => r.StatusCode == HttpStatusCode.OK).ToList();
        var conflictResponses = responses.Where(r => r.StatusCode == HttpStatusCode.Conflict).ToList();

        Assert.Single(okResponses);
        Assert.Equal(4, conflictResponses.Count);

        var createdOrder = await okResponses[0].Content.ReadFromJsonAsync<PaymentOrderResponseDto>(JsonOptions);
        Assert.NotNull(createdOrder);

        // 2. Concurrent mock settlement on the same reservation -> all return 200 (1 settles, others replay idempotently),
        //    and DB has exactly 1 Succeeded payment and 1 PaymentCompleted BusinessEvent
        var settleTasks = Enumerable.Range(1, 4)
            .Select(_ => consumer1Client.PostAsJsonAsync(
                $"/api/bills/{_concurrencyBillId}/payments/mock",
                new ExecuteMockPaymentRequest(createdOrder.PaymentTransactionId, "UPI", "Success")))
            .ToArray();

        var settleResponses = await Task.WhenAll(settleTasks);
        Assert.All(settleResponses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var succeededCount = await db.PaymentTransactions.AsNoTracking()
            .CountAsync(p => p.BillId == _concurrencyBillId && p.Status == "Succeeded");
        Assert.Equal(1, succeededCount);

        var eventCount = await db.BusinessEvents.AsNoTracking()
            .CountAsync(e => e.EventId == $"payment-completed:{_concurrencyBillId}");
        Assert.Equal(1, eventCount);
    }

    [Fact]
    public async Task DisabledMockProvider_RejectsOrderAndExecution()
    {
        await using var disabledFactory = new WebApplicationFactory<Program>().WithWebHostBuilder(webBuilder =>
        {
            webBuilder.UseEnvironment("Development");
            webBuilder.UseSetting("ConnectionStrings:DefaultConnection", _testConnectionString);
            webBuilder.UseSetting("Jwt:Issuer", "MDMS.API.M07Test");
            webBuilder.UseSetting("Jwt:Audience", "MDMS.Clients.M07Test");
            webBuilder.UseSetting("Jwt:SigningKey", "M07_1_Test_SigningKey_AtLeast32Chars_2026!");
            webBuilder.UseSetting("Jwt:AccessTokenLifetimeMinutes", "60");
            webBuilder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            webBuilder.UseSetting("Payments:EnableMockProvider", "false");
        });

        using var client = await CreateAuthenticatedClientAsync("m07.consumer1@test.local", "TestPass@2026!", disabledFactory);
        var orderResp = await client.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "Simulated", "idem-disabled-001"));
        Assert.Equal(HttpStatusCode.BadRequest, orderResp.StatusCode);

        var mockResp = await client.PostAsJsonAsync(
            $"/api/bills/{_unpaidBillId}/payments/mock",
            new ExecuteMockPaymentRequest(1, "Simulated", "Success"));
        Assert.Equal(HttpStatusCode.BadRequest, mockResp.StatusCode);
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

        var zone = new Zone { ZoneName = "M07-Test-Zone", Status = "Active" };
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

        async Task<int> CreateUserAsync(string email, string name, string role, int? zoneId)
        {
            var user = new User
            {
                FullName = name,
                Email = email,
                UserName = email,
                Status = "Active",
                ZoneId = zoneId,
                EmailConfirmed = true
            };
            var result = await userManager.CreateAsync(user, "TestPass@2026!");
            if (!result.Succeeded)
            {
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
            }
            await roleAssignment.SetSingleRoleAsync(user, role);
            return user.Id;
        }

        _enterpriseAdminId = await CreateUserAsync("m07.admin@test.local", "M07 Admin", MdmsRoles.EnterpriseAdmin, null);
        _consumer1Id = await CreateUserAsync("m07.consumer1@test.local", "M07 Consumer One", MdmsRoles.Consumer, _zoneId);
        _consumer2Id = await CreateUserAsync("m07.consumer2@test.local", "M07 Consumer Two", MdmsRoles.Consumer, _zoneId);

        var meters = new[]
        {
            new Meter { MeterNumber = "M07-MTR-01", OwnerUserId = _consumer1Id, ZoneId = _zoneId, Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { MeterNumber = "M07-MTR-02", OwnerUserId = _consumer1Id, ZoneId = _zoneId, Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { MeterNumber = "M07-MTR-03", OwnerUserId = _consumer1Id, ZoneId = _zoneId, Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { MeterNumber = "M07-MTR-04", OwnerUserId = _consumer1Id, ZoneId = _zoneId, Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { MeterNumber = "M07-MTR-05", OwnerUserId = _consumer1Id, ZoneId = _zoneId, Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { MeterNumber = "M07-MTR-06", OwnerUserId = _consumer1Id, ZoneId = _zoneId, Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) }
        };
        dbContext.Meters.AddRange(meters);
        await dbContext.SaveChangesAsync();

        var snapshotJson = """{"Mode":0,"Slab1Rate":3.50,"Slab2Rate":4.80,"Slab3Rate":6.00,"FixedCharge":50.00,"TaxRate":0.05,"LateFee":25.00,"FixedTariffRatePerKwh":5.00}""";
        var month = new DateOnly(2026, 11, 1);

        var todayUtc = DateOnly.FromDateTime(_timeProvider.GetUtcNow().UtcDateTime);
        var unpaidBill = new Bill
        {
            MeterId = meters[0].MeterId,
            UserId = _consumer1Id,
            BillingMonth = month,
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 256.000000m,
            TariffMode = "Slab",
            TariffSnapshotJson = snapshotJson,
            EnergyCharge = 1168.38m,
            FixedCharge = 50.00m,
            TaxAmount = 58.42m,
            LateFee = 0.00m,
            TotalAmount = 1276.80m,
            Currency = "INR",
            DueDate = todayUtc.AddDays(10),
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        };

        var paidBill = new Bill
        {
            MeterId = meters[1].MeterId,
            UserId = _consumer1Id,
            BillingMonth = month,
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 100.000000m,
            TariffMode = "Fixed",
            TariffSnapshotJson = snapshotJson,
            EnergyCharge = 500.00m,
            FixedCharge = 0.00m,
            TaxAmount = 0.00m,
            LateFee = 0.00m,
            TotalAmount = 500.00m,
            Currency = "INR",
            DueDate = todayUtc.AddDays(10),
            Status = "Paid",
            PaidOn = todayUtc.AddDays(-2),
            GeneratedAtUtc = DateTime.UtcNow
        };

        var overduePendingBill = new Bill
        {
            MeterId = meters[2].MeterId,
            UserId = _consumer1Id,
            BillingMonth = month,
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 256.000000m,
            TariffMode = "Slab",
            TariffSnapshotJson = snapshotJson,
            EnergyCharge = 1168.38m,
            FixedCharge = 50.00m,
            TaxAmount = 58.42m,
            LateFee = 0.00m,
            TotalAmount = 1276.80m,
            Currency = "INR",
            DueDate = todayUtc.AddDays(-2),
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        };

        var invalidCurrencyBill = new Bill
        {
            MeterId = meters[3].MeterId,
            UserId = _consumer1Id,
            BillingMonth = month,
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 10m,
            TariffMode = "Fixed",
            TariffSnapshotJson = snapshotJson,
            EnergyCharge = 50.00m,
            TotalAmount = 50.00m,
            Currency = "USD",
            DueDate = todayUtc.AddDays(10),
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        };

        var zeroAmountBill = new Bill
        {
            MeterId = meters[4].MeterId,
            UserId = _consumer1Id,
            BillingMonth = month,
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 0m,
            TariffMode = "Fixed",
            TariffSnapshotJson = snapshotJson,
            EnergyCharge = 0.00m,
            TotalAmount = 0.00m,
            Currency = "INR",
            DueDate = todayUtc.AddDays(10),
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        };

        var concurrencyBill = new Bill
        {
            MeterId = meters[5].MeterId,
            UserId = _consumer1Id,
            BillingMonth = month,
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 100.000000m,
            TariffMode = "Fixed",
            TariffSnapshotJson = snapshotJson,
            EnergyCharge = 500.00m,
            TotalAmount = 500.00m,
            Currency = "INR",
            DueDate = todayUtc.AddDays(10),
            Status = "Pending",
            GeneratedAtUtc = DateTime.UtcNow
        };

        dbContext.Bills.AddRange(unpaidBill, paidBill, overduePendingBill, invalidCurrencyBill, zeroAmountBill, concurrencyBill);
        await dbContext.SaveChangesAsync();

        _unpaidBillId = unpaidBill.BillId;
        _paidBillId = paidBill.BillId;
        _overduePendingBillId = overduePendingBill.BillId;
        _invalidCurrencyBillId = invalidCurrencyBill.BillId;
        _zeroAmountBillId = zeroAmountBill.BillId;
        _concurrencyBillId = concurrencyBill.BillId;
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
