using System.ComponentModel.DataAnnotations;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Security;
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
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MDMS.Tests;

public sealed class S02PaymentsHistoryAndReceiptTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_s02_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private WebApplicationFactory<Program> _factory = null!;
    private HttpClient _client = null!;

    private int _zoneAId;
    private int _zoneBId;
    private int _consumerAId;
    private int _consumerBId;
    private int _meterAId;
    private int _meterBId;
    private int _billAPaidId;
    private int _billAUnpaidForMockId;
    private int _billBPaidId;
    private long _txASucceededId;
    private long _txAFailedId;
    private long _txACapturedUnappliedId;
    private long _txBSucceededId;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        _testConnectionString = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        }.ConnectionString;

        _factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webHost =>
        {
            webHost.ConfigureLogging(logging => logging.ClearProviders().AddConsole());
            webHost.UseEnvironment("Development");
            webHost.UseSetting("ConnectionStrings:DefaultConnection", _testConnectionString);
            webHost.UseSetting("Jwt:Issuer", M03AuthWebAppFixture.TestIssuer);
            webHost.UseSetting("Jwt:Audience", M03AuthWebAppFixture.TestAudience);
            webHost.UseSetting("Jwt:SigningKey", M03AuthWebAppFixture.TestSigningKey);
            webHost.UseSetting("Jwt:AccessTokenLifetimeMinutes", "30");
            webHost.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            webHost.UseSetting("AuthRateLimiting:LoginPermitLimit", "100");
            webHost.UseSetting("AuthRateLimiting:LoginWindowSeconds", "60");
            webHost.UseSetting("Payments:EnableMockProvider", "true");
            webHost.UseSetting("Payments:EnableRazorpay", "false");
        });

        _client = _factory.CreateClient();

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await db.Database.MigrateAsync();
        await SeedTestDataAsync(scope.ServiceProvider, db);
    }

    public async Task DisposeAsync()
    {
        _client.Dispose();
        await _factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public void PaymentPagedQuery_Validation_RejectsInvalidFiltersAndSort()
    {
        var validQuery = new PaymentPagedQuery
        {
            Status = "Succeeded",
            Provider = "Mock",
            SortBy = "completedAtUtc",
            SortDir = "desc",
            From = new DateOnly(2026, 12, 1),
            To = new DateOnly(2026, 12, 9)
        };
        Assert.Empty(ValidateQuery(validQuery));

        var invalidStatus = new PaymentPagedQuery { Status = "UnknownStatus" };
        Assert.NotEmpty(ValidateQuery(invalidStatus));

        var invalidProvider = new PaymentPagedQuery { Provider = "Stripe" };
        Assert.NotEmpty(ValidateQuery(invalidProvider));

        var invalidSort = new PaymentPagedQuery { SortBy = "secretField" };
        Assert.NotEmpty(ValidateQuery(invalidSort));

        var invalidDates = new PaymentPagedQuery
        {
            From = new DateOnly(2026, 12, 10),
            To = new DateOnly(2026, 12, 1)
        };
        Assert.NotEmpty(ValidateQuery(invalidDates));
    }

    [Fact]
    public async Task PaymentHistoryPaged_EnforcesRoleScope_Filters_Sorting_AndDoesNotMutate()
    {
        var consumerAToken = await LoginAsync("s02.consumer.a@test.local");
        var consumerBToken = await LoginAsync("s02.consumer.b@test.local");
        var zoneAdminAToken = await LoginAsync("s02.zone.a@test.local");
        var enterpriseToken = await LoginAsync("s02.enterprise@test.local");

        // ConsumerA sees own transactions (including Succeeded, Failed, CapturedUnapplied)
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerAToken);
        var ownPage = await _client.GetFromJsonAsync<PagedResult<PaymentTransactionDto>>("/api/payments/paged?page=1&pageSize=10");
        Assert.NotNull(ownPage);
        Assert.Equal(3, ownPage.TotalCount);
        Assert.All(ownPage.Items, item => Assert.Equal(_consumerAId, item.UserId));
        Assert.Contains(ownPage.Items, item => item.Status == "Succeeded" && item.Amount == 1301.80m && item.ReceiptNumber == $"RCP-2026-{_txASucceededId:D6}");
        Assert.Contains(ownPage.Items, item => item.Status == "Failed" && item.FailureReason == "Simulated UPI timeout");

        // Filter by Status=Failed and BillId
        var failedOnly = await _client.GetFromJsonAsync<PagedResult<PaymentTransactionDto>>(
            $"/api/payments/paged?billId={_billAPaidId}&status=Failed&provider=Mock");
        Assert.NotNull(failedOnly);
        var failedRow = Assert.Single(failedOnly.Items);
        Assert.Equal(_txAFailedId, failedRow.PaymentTransactionId);

        // Search by ReceiptNumber
        var byReceiptSearch = await _client.GetFromJsonAsync<PagedResult<PaymentTransactionDto>>(
            $"/api/payments/paged?search=RCP-2026-{_txASucceededId:D6}");
        Assert.NotNull(byReceiptSearch);
        var matchedRow = Assert.Single(byReceiptSearch.Items);
        Assert.Equal(_txASucceededId, matchedRow.PaymentTransactionId);

        // ConsumerB cannot query ConsumerA's userId or ZoneA
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerBToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/paged?userId={_consumerAId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/paged?zoneId={_zoneAId}")).StatusCode);

        // ZoneAdminA sees ZoneA transactions only; 403 on ZoneB
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", zoneAdminAToken);
        var zoneAPage = await _client.GetFromJsonAsync<PagedResult<PaymentTransactionDto>>("/api/payments/paged?page=1&pageSize=10");
        Assert.NotNull(zoneAPage);
        Assert.Equal(3, zoneAPage.TotalCount);
        Assert.All(zoneAPage.Items, item => Assert.Equal(_meterAId, item.MeterId));
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/paged?zoneId={_zoneBId}")).StatusCode);

        // EnterpriseAdmin sees all 4 transactions across zones; amount desc breaks ties by PaymentTransactionId desc
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", enterpriseToken);
        var allPage = await _client.GetFromJsonAsync<PagedResult<PaymentTransactionDto>>("/api/payments/paged?sortBy=amount&sortDir=desc&page=1&pageSize=10");
        Assert.NotNull(allPage);
        Assert.Equal(4, allPage.TotalCount);
        Assert.Equal(_txACapturedUnappliedId, allPage.Items[0].PaymentTransactionId);
        Assert.Equal(_txBSucceededId, allPage.Items[^1].PaymentTransactionId);

        var amountAscPage = await _client.GetFromJsonAsync<PagedResult<PaymentTransactionDto>>("/api/payments/paged?sortBy=amount&sortDir=asc&page=1&pageSize=10");
        Assert.NotNull(amountAscPage);
        Assert.Equal(_txBSucceededId, amountAscPage.Items[0].PaymentTransactionId);
    }

    [Fact]
    public async Task ReceiptMetadataAndPdf_ValidateSucceededStatus_Ownership_AndFileIntegrity()
    {
        var consumerAToken = await LoginAsync("s02.consumer.a@test.local");
        var consumerBToken = await LoginAsync("s02.consumer.b@test.local");
        var zoneAdminBToken = await LoginAsync("s02.zone.b@test.local");
        var enterpriseToken = await LoginAsync("s02.enterprise@test.local");

        // ConsumerA gets valid metadata matching stored amount + valid PDF bytes
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerAToken);
        var metadata = await _client.GetFromJsonAsync<PaymentReceiptMetadataDto>($"/api/payments/{_txASucceededId}/receipt/metadata");
        Assert.NotNull(metadata);
        Assert.Equal(_txASucceededId, metadata.PaymentTransactionId);
        Assert.Equal(1301.80m, metadata.Amount);
        Assert.Equal("INR", metadata.Currency);
        Assert.Equal("S02-MTR-A", metadata.MeterNumber);
        Assert.Equal($"RCP-2026-{_txASucceededId:D6}", metadata.ReceiptNumber);

        var pdfResponse = await _client.GetAsync($"/api/payments/{_txASucceededId}/receipt");
        Assert.Equal(HttpStatusCode.OK, pdfResponse.StatusCode);
        Assert.Equal("application/pdf", pdfResponse.Content.Headers.ContentType?.MediaType);
        var fileName = pdfResponse.Content.Headers.ContentDisposition?.FileNameStar
            ?? pdfResponse.Content.Headers.ContentDisposition?.FileName;
        Assert.NotNull(fileName);
        Assert.Contains(".pdf", fileName, StringComparison.OrdinalIgnoreCase);

        var pdfBytes = await pdfResponse.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 500, "Generated PDF receipt should have substantial byte content.");
        var pdfHeader = Encoding.ASCII.GetString(pdfBytes, 0, Math.Min(5, pdfBytes.Length));
        Assert.Equal("%PDF-", pdfHeader);

        // Non-succeeded payments must return 409 Conflict (Failed and CapturedUnapplied)
        Assert.Equal(HttpStatusCode.Conflict, (await _client.GetAsync($"/api/payments/{_txAFailedId}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.GetAsync($"/api/payments/{_txAFailedId}/receipt/metadata")).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _client.GetAsync($"/api/payments/{_txACapturedUnappliedId}/receipt")).StatusCode);

        // Invalid or non-existent IDs
        Assert.Equal(HttpStatusCode.BadRequest, (await _client.GetAsync("/api/payments/0/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _client.GetAsync("/api/payments/999999/receipt")).StatusCode);

        // Foreign ConsumerB and foreign ZoneAdminB denied with 403 Forbidden
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerBToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/{_txASucceededId}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/{_txASucceededId}/receipt/metadata")).StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", zoneAdminBToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/{_txASucceededId}/receipt")).StatusCode);

        // EnterpriseAdmin can download ConsumerB's succeeded receipt
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", enterpriseToken);
        var entPdf = await _client.GetAsync($"/api/payments/{_txBSucceededId}/receipt");
        Assert.Equal(HttpStatusCode.OK, entPdf.StatusCode);
    }

    [Fact]
    public async Task ReceiptPermission_RevocationAndRestore_AffectExistingSessionAndDirectApi()
    {
        var consumerToken = await LoginAsync("s02.consumer.a@test.local");
        var enterpriseToken = await LoginAsync("s02.enterprise@test.local");

        using var revoke = Authorized(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken);
        revoke.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
            new RolePermissionItemUpdate(MdmsRoles.Consumer, RolePermissionKeys.PaymentsReceiptDownload, false)
        ]));
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(revoke)).StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerToken);
        var current = await _client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.NotNull(current?.EffectivePermissions);
        Assert.False(current!.EffectivePermissions![RolePermissionKeys.PaymentsReceiptDownload]);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/{_txASucceededId}/receipt")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await _client.GetAsync($"/api/payments/{_txASucceededId}/receipt/metadata")).StatusCode);

        using var restore = Authorized(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken);
        restore.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
            new RolePermissionItemUpdate(MdmsRoles.Consumer, RolePermissionKeys.PaymentsReceiptDownload, true)
        ]));
        Assert.Equal(HttpStatusCode.OK, (await _client.SendAsync(restore)).StatusCode);

        var restored = await _client.GetFromJsonAsync<AuthUserDto>("/api/auth/me");
        Assert.True(restored!.EffectivePermissions![RolePermissionKeys.PaymentsReceiptDownload]);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync($"/api/payments/{_txASucceededId}/receipt")).StatusCode);
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    [Fact]
    public async Task EndToEnd_MockPayment_AppearsInPagedHistory_AndProducesDownloadableReceiptPdf()
    {
        var consumerAToken = await LoginAsync("s02.consumer.a@test.local");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerAToken);

        var orderResp = await _client.PostAsJsonAsync(
            $"/api/bills/{_billAUnpaidForMockId}/payments/order",
            new CreatePaymentOrderRequest("Mock", "UPI", $"s02-e2e-{Guid.NewGuid():N}"));
        orderResp.EnsureSuccessStatusCode();
        var order = await orderResp.Content.ReadFromJsonAsync<PaymentOrderResponseDto>();
        Assert.NotNull(order);

        var execResp = await _client.PostAsJsonAsync(
            $"/api/bills/{_billAUnpaidForMockId}/payments/mock",
            new ExecuteMockPaymentRequest(order.PaymentTransactionId, "UPI", "Success"));
        execResp.EnsureSuccessStatusCode();
        var paymentResult = await execResp.Content.ReadFromJsonAsync<PaymentResultDto>();
        Assert.NotNull(paymentResult);
        Assert.Equal("Succeeded", paymentResult.Status);

        var history = await _client.GetFromJsonAsync<PagedResult<PaymentTransactionDto>>(
            $"/api/payments/paged?billId={_billAUnpaidForMockId}&status=Succeeded");
        Assert.NotNull(history);
        var row = Assert.Single(history.Items);
        Assert.Equal(order.PaymentTransactionId, row.PaymentTransactionId);
        Assert.Equal(paymentResult.ReceiptNumber, row.ReceiptNumber);

        var pdfResp = await _client.GetAsync($"/api/payments/{order.PaymentTransactionId}/receipt");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(pdfBytes, 0, 5));
    }

    private static IReadOnlyList<ValidationResult> ValidateQuery(PaymentPagedQuery query)
    {
        var results = new List<ValidationResult>();
        Validator.TryValidateObject(query, new ValidationContext(query), results, validateAllProperties: true);
        return results;
    }

    private async Task<string> LoginAsync(string email)
    {
        _client.DefaultRequestHeaders.Authorization = null;
        var response = await _client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        return login.AccessToken;
    }

    private async Task SeedTestDataAsync(IServiceProvider sp, MdmsDbContext db)
    {
        var nowUtc = new DateTime(2026, 12, 9, 5, 0, 0, DateTimeKind.Utc);
        db.EnterpriseSettings.Add(new EnterpriseSetting
        {
            TimeZone = "Asia/Kolkata",
            Currency = "INR",
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            DateFormat = "dd/MM/yyyy"
        });

        var zoneA = new Zone { ZoneName = "S02 Zone A", Location = "Mangalore", Pincode = "575001", Status = "Active" };
        var zoneB = new Zone { ZoneName = "S02 Zone B", Location = "Udupi", Pincode = "576101", Status = "Active" };
        db.Zones.AddRange(zoneA, zoneB);
        await db.SaveChangesAsync();
        _zoneAId = zoneA.ZoneId;
        _zoneBId = zoneB.ZoneId;

        var userManager = sp.GetRequiredService<UserManager<User>>();
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole<int>>>();
        var roleAssignment = sp.GetRequiredService<SingleRoleAssignmentService>();

        foreach (var roleName in new[] { MdmsRoles.EnterpriseAdmin, MdmsRoles.ZoneAdmin, MdmsRoles.Consumer })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole<int>(roleName));
            }
        }

        async Task<User> CreateUserAsync(string email, string fullName, string role, int? zoneId)
        {
            var user = new User
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                PhoneNumber = "9845099999",
                Status = "Active",
                ZoneId = zoneId
            };
            var res = await userManager.CreateAsync(user, M03AuthWebAppFixture.SeedPassword);
            Assert.True(res.Succeeded, string.Join("; ", res.Errors.Select(e => e.Description)));
            await roleAssignment.SetSingleRoleAsync(user, role);
            return user;
        }

        await CreateUserAsync("s02.enterprise@test.local", "S02 Enterprise", MdmsRoles.EnterpriseAdmin, null);
        await CreateUserAsync("s02.zone.a@test.local", "S02 Zone Admin A", MdmsRoles.ZoneAdmin, _zoneAId);
        await CreateUserAsync("s02.zone.b@test.local", "S02 Zone Admin B", MdmsRoles.ZoneAdmin, _zoneBId);
        var consumerA = await CreateUserAsync("s02.consumer.a@test.local", "S02 Consumer A", MdmsRoles.Consumer, _zoneAId);
        var consumerB = await CreateUserAsync("s02.consumer.b@test.local", "S02 Consumer B", MdmsRoles.Consumer, _zoneBId);
        _consumerAId = consumerA.Id;
        _consumerBId = consumerB.Id;

        var meterA = new Meter { OwnerUserId = _consumerAId, ZoneId = _zoneAId, MeterNumber = "S02-MTR-A", Status = "Active" };
        var meterB = new Meter { OwnerUserId = _consumerBId, ZoneId = _zoneBId, MeterNumber = "S02-MTR-B", Status = "Active" };
        db.Meters.AddRange(meterA, meterB);
        await db.SaveChangesAsync();
        _meterAId = meterA.MeterId;
        _meterBId = meterB.MeterId;

        var billAPaid = new Bill
        {
            MeterId = _meterAId,
            UserId = _consumerAId,
            BillingMonth = new DateOnly(2026, 11, 1),
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 256m,
            TariffMode = "Slab",
            TariffSnapshotJson = "{\"mode\":\"Slab\"}",
            EnergyCharge = 1166.00m,
            FixedCharge = 50.00m,
            TaxAmount = 60.80m,
            LateFee = 25.00m,
            TotalAmount = 1301.80m,
            Currency = "INR",
            DueDate = new DateOnly(2026, 12, 12),
            Status = "Paid",
            PaidOn = new DateOnly(2026, 12, 9),
            GeneratedAtUtc = nowUtc.AddDays(-8),
            LateFeeAppliedAtUtc = nowUtc.AddDays(-1),
            ConcurrencyStamp = Guid.NewGuid()
        };

        var billAUnpaid = new Bill
        {
            MeterId = _meterAId,
            UserId = _consumerAId,
            BillingMonth = new DateOnly(2026, 12, 1),
            BillingPeriodStart = new DateOnly(2026, 12, 1),
            BillingPeriodEnd = new DateOnly(2026, 12, 9),
            TotalConsumption = 100m,
            TariffMode = "Slab",
            TariffSnapshotJson = "{\"mode\":\"Slab\"}",
            EnergyCharge = 350.00m,
            FixedCharge = 50.00m,
            TaxAmount = 20.00m,
            LateFee = 0.00m,
            TotalAmount = 420.00m,
            Currency = "INR",
            DueDate = new DateOnly(2027, 1, 12),
            Status = "Pending",
            GeneratedAtUtc = nowUtc,
            ConcurrencyStamp = Guid.NewGuid()
        };

        var billBPaid = new Bill
        {
            MeterId = _meterBId,
            UserId = _consumerBId,
            BillingMonth = new DateOnly(2026, 11, 1),
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 100m,
            TariffMode = "Fixed",
            TariffSnapshotJson = "{\"mode\":\"Fixed\"}",
            EnergyCharge = 500.00m,
            FixedCharge = 0.00m,
            TaxAmount = 0.00m,
            LateFee = 0.00m,
            TotalAmount = 500.00m,
            Currency = "INR",
            DueDate = new DateOnly(2026, 12, 12),
            Status = "Paid",
            PaidOn = new DateOnly(2026, 12, 8),
            GeneratedAtUtc = nowUtc.AddDays(-8),
            ConcurrencyStamp = Guid.NewGuid()
        };

        db.Bills.AddRange(billAPaid, billAUnpaid, billBPaid);
        await db.SaveChangesAsync();
        _billAPaidId = billAPaid.BillId;
        _billAUnpaidForMockId = billAUnpaid.BillId;
        _billBPaidId = billBPaid.BillId;

        var txFailed = new PaymentTransaction
        {
            BillId = _billAPaidId,
            UserId = _consumerAId,
            Provider = "Mock",
            PaymentMethod = "UPI",
            Amount = 1301.80m,
            AmountMinorUnits = 130180,
            ReservedAmount = 1301.80m,
            Currency = "INR",
            Status = "Failed",
            IdempotencyKey = "s02-fail-1",
            GatewayOrderId = "MOCK-ORD-FAIL-1",
            FailureCode = "simulated_failure",
            FailureReason = "Simulated UPI timeout",
            CreatedAtUtc = nowUtc.AddMinutes(-30),
            CompletedAtUtc = nowUtc.AddMinutes(-29)
        };
        var txSucceededA = new PaymentTransaction
        {
            BillId = _billAPaidId,
            UserId = _consumerAId,
            Provider = "Razorpay",
            PaymentMethod = "Card",
            Amount = 1301.80m,
            AmountMinorUnits = 130180,
            ReservedAmount = 1301.80m,
            Currency = "INR",
            Status = "Succeeded",
            IdempotencyKey = "s02-ok-a",
            GatewayOrderId = "order_s02_a",
            GatewayPaymentId = "pay_s02_a",
            CreatedAtUtc = nowUtc.AddMinutes(-20),
            VerifiedAtUtc = nowUtc.AddMinutes(-19),
            CompletedAtUtc = nowUtc.AddMinutes(-19)
        };
        var txCapturedUnapplied = new PaymentTransaction
        {
            BillId = _billAPaidId,
            UserId = _consumerAId,
            Provider = "Razorpay",
            PaymentMethod = "NetBanking",
            Amount = 1301.80m,
            AmountMinorUnits = 130180,
            ReservedAmount = 1301.80m,
            Currency = "INR",
            Status = "CapturedUnapplied",
            IdempotencyKey = "s02-unapplied-a",
            GatewayOrderId = "order_s02_unapplied",
            GatewayPaymentId = "pay_s02_unapplied",
            ReconciliationNote = "Duplicate external capture preserved",
            CreatedAtUtc = nowUtc.AddMinutes(-10),
            VerifiedAtUtc = nowUtc.AddMinutes(-9)
        };
        var txSucceededB = new PaymentTransaction
        {
            BillId = _billBPaidId,
            UserId = _consumerBId,
            Provider = "Mock",
            PaymentMethod = "Simulated",
            Amount = 500.00m,
            AmountMinorUnits = 50000,
            ReservedAmount = 500.00m,
            Currency = "INR",
            Status = "Succeeded",
            IdempotencyKey = "s02-ok-b",
            GatewayOrderId = "MOCK-ORD-B",
            GatewayPaymentId = "MOCK-PAY-B",
            CreatedAtUtc = nowUtc.AddMinutes(-15),
            VerifiedAtUtc = nowUtc.AddMinutes(-14),
            CompletedAtUtc = nowUtc.AddMinutes(-14)
        };

        db.PaymentTransactions.AddRange(txFailed, txSucceededA, txCapturedUnapplied, txSucceededB);
        await db.SaveChangesAsync();

        txSucceededA.ReceiptNumber = $"RCP-2026-{txSucceededA.PaymentTransactionId:D6}";
        txSucceededB.ReceiptNumber = $"RCP-2026-{txSucceededB.PaymentTransactionId:D6}";
        await db.SaveChangesAsync();

        _txAFailedId = txFailed.PaymentTransactionId;
        _txASucceededId = txSucceededA.PaymentTransactionId;
        _txACapturedUnappliedId = txCapturedUnapplied.PaymentTransactionId;
        _txBSucceededId = txSucceededB.PaymentTransactionId;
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
        if (string.IsNullOrWhiteSpace(connectionString)) return;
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
}
