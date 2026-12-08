using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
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

public sealed class M06BillGenerationIntegrationTests : IAsyncLifetime
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly string _testDatabaseName = $"mdms_m06_2_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private WebApplicationFactory<Program> _factory = null!;
    private MutableTimeProvider _timeProvider = null!;

    private int _enterpriseAdminId;
    private int _zone1Id;
    private int _zone2Id;
    private int _zone1AdminId;
    private int _consumer1Id;
    private int _consumer2Id;

    private int _meter256Id;
    private int _meterSecondForConsumer1Id;
    private int _meterZeroUsageId;
    private int _meterNewNoReadingsId;
    private int _meterDeactivatedHistoricalId;
    private int _meterZone2Id;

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
            webBuilder.UseSetting("Jwt:Issuer", "MDMS.API.M06Test");
            webBuilder.UseSetting("Jwt:Audience", "MDMS.Clients.M06Test");
            webBuilder.UseSetting("Jwt:SigningKey", "M06_2_Test_SigningKey_AtLeast32Chars_2026!");
            webBuilder.UseSetting("Jwt:AccessTokenLifetimeMinutes", "60");
            webBuilder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");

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
    public async Task EndToEnd_DryRun_Generate_DuplicateSkip_SnapshotImmutability_Api_And_Pdf()
    {
        using var adminClient = await CreateAuthenticatedClientAsync("m062.enterprise@test.local", "TestPass@2026!");

        // 1. Dry-run must not persist bills, billDays, businessEvents, or billing audit logs
        var dryRunResp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11", DryRun: true));
        Assert.Equal(HttpStatusCode.OK, dryRunResp.StatusCode);
        var dryRunResult = await dryRunResp.Content.ReadFromJsonAsync<GenerateBillsResponse>(JsonOptions);
        Assert.NotNull(dryRunResult);
        Assert.True(dryRunResult.DryRun);
        Assert.Equal("2026-11", dryRunResult.BillingMonth);
        Assert.Equal("Slab", dryRunResult.TariffMode);
        Assert.Equal(5, dryRunResult.GeneratedCount); // 256, second, zero, deactivated, zone2
        Assert.Equal(1, dryRunResult.SkippedCount);   // new meter with no readings

        using (var checkScope = _factory.Services.CreateScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.Equal(0, await db.Bills.CountAsync());
            Assert.Equal(0, await db.BillDays.CountAsync());
            Assert.Equal(0, await db.BusinessEvents.CountAsync());
            Assert.Equal(0, await db.AuditLogs.CountAsync(a => a.Action == "Billing.GenerateBill"));
        }

        // 2. Actual generation persists bills, BillDays, BusinessEvents, and AuditLogs atomically
        var genResp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11", DryRun: false));
        Assert.Equal(HttpStatusCode.OK, genResp.StatusCode);
        var genResult = await genResp.Content.ReadFromJsonAsync<GenerateBillsResponse>(JsonOptions);
        Assert.NotNull(genResult);
        Assert.False(genResult.DryRun);
        Assert.Equal(5, genResult.GeneratedCount);
        Assert.Equal(1, genResult.SkippedCount);
        Assert.Contains(genResult.SkippedItems, s => s.MeterId == _meterNewNoReadingsId);

        int bill256Id;
        using (var verifyScope = _factory.Services.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();

            var bills = await db.Bills.Include(b => b.BillDays).ToListAsync();
            Assert.Equal(5, bills.Count);

            // Consumer 1 owns four eligible meters -> separate meter-level bills
            var consumer1Bills = bills.Where(b => b.UserId == _consumer1Id).ToList();
            Assert.Equal(4, consumer1Bills.Count);
            Assert.Contains(consumer1Bills, b => b.MeterId == _meter256Id);
            Assert.Contains(consumer1Bills, b => b.MeterId == _meterSecondForConsumer1Id);
            Assert.Contains(consumer1Bills, b => b.MeterId == _meterZeroUsageId);
            Assert.Contains(consumer1Bills, b => b.MeterId == _meterDeactivatedHistoricalId);

            // Official 256 kWh bill verification
            var bill256 = bills.Single(b => b.MeterId == _meter256Id);
            bill256Id = bill256.BillId;
            Assert.Equal(256.000000m, bill256.TotalConsumption);
            Assert.Equal("Slab", bill256.TariffMode);
            Assert.Equal(1166.00m, bill256.EnergyCharge);
            Assert.Equal(50.00m, bill256.FixedCharge);
            Assert.Equal(60.80m, bill256.TaxAmount);
            Assert.Equal(0.00m, bill256.LateFee);
            Assert.Equal(1276.80m, bill256.TotalAmount);
            Assert.Equal("INR", bill256.Currency);
            Assert.Equal(new DateOnly(2026, 12, 12), bill256.DueDate);
            Assert.Equal("Pending", bill256.Status);
            Assert.Equal(30, bill256.BillDays.Count);
            Assert.Equal(256.000000m, bill256.BillDays.Sum(d => d.Consumption));
            Assert.Equal(1276.80m, bill256.BillDays.Sum(d => d.Cost));

            // Zero consumption meter billed with fixed charge + tax (52.50)
            var zeroBill = bills.Single(b => b.MeterId == _meterZeroUsageId);
            Assert.Equal(0m, zeroBill.TotalConsumption);
            Assert.Equal(52.50m, zeroBill.TotalAmount);
            Assert.Equal(52.50m, zeroBill.BillDays.Sum(d => d.Cost));

            // Deactivated meter with historical consumption in Nov 2026 was billed
            var deactBill = bills.Single(b => b.MeterId == _meterDeactivatedHistoricalId);
            Assert.Equal(100.000000m, deactBill.TotalConsumption);
            Assert.Equal(420.00m, deactBill.TotalAmount);

            // BusinessEvents & AuditLogs
            var events = await db.BusinessEvents.ToListAsync();
            Assert.Equal(5, events.Count);
            Assert.All(events, e =>
            {
                Assert.Equal("BillGenerated", e.EventType);
                Assert.Equal("Pending", e.Status);
            });

            var audits = await db.AuditLogs.Where(a => a.Action == "Billing.GenerateBill").ToListAsync();
            Assert.Equal(5, audits.Count);
            Assert.All(audits, a => Assert.Equal(_enterpriseAdminId, a.UserId));
        }

        // 3. Repeat generation for same month -> idempotent skip, no duplicates
        var repeatResp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11"));
        Assert.Equal(HttpStatusCode.OK, repeatResp.StatusCode);
        var repeatResult = await repeatResp.Content.ReadFromJsonAsync<GenerateBillsResponse>(JsonOptions);
        Assert.NotNull(repeatResult);
        Assert.Equal(0, repeatResult.GeneratedCount);
        Assert.Equal(6, repeatResult.SkippedCount);

        using (var countScope = _factory.Services.CreateScope())
        {
            var db = countScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.Equal(5, await db.Bills.CountAsync());
            Assert.Equal(5, await db.BusinessEvents.CountAsync());
        }

        // 4. Changing EnterpriseSettings (Fixed mode + USD) does not alter existing November bills
        using (var updateScope = _factory.Services.CreateScope())
        {
            var db = updateScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var setting = await db.EnterpriseSettings.FirstAsync();
            setting.TariffMode = "Fixed";
            setting.FixedTariffRate = 6.50m;
            setting.Currency = "USD";
            await db.SaveChangesAsync();
        }

        // Selected-meter generation for historical month 2026-10 uses new Fixed tariff
        var octResp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-10", MeterIds: [_meter256Id]));
        Assert.Equal(HttpStatusCode.OK, octResp.StatusCode);
        var octResult = await octResp.Content.ReadFromJsonAsync<GenerateBillsResponse>(JsonOptions);
        Assert.NotNull(octResult);
        Assert.Equal("Fixed", octResult.TariffMode);
        Assert.Equal(1, octResult.GeneratedCount);

        // 5. Retrieve November 256-kWh bill via existing APIs & verify immutable snapshot + PDF
        var detailResp = await adminClient.GetAsync($"/api/bills/{bill256Id}/details");
        Assert.Equal(HttpStatusCode.OK, detailResp.StatusCode);
        var detail = await detailResp.Content.ReadFromJsonAsync<BillDetailDto>(JsonOptions);
        Assert.NotNull(detail);
        Assert.Equal(_meter256Id, detail.MeterId);
        Assert.Equal("M062-256", detail.MeterNumber);
        Assert.Equal("Slab", detail.TariffMode);
        Assert.Equal("INR", detail.Currency); // Must remain INR even after EnterpriseSettings.Currency changed to USD
        Assert.Equal(1166.00m, detail.EnergyCharge);
        Assert.Equal(50.00m, detail.FixedCharge);
        Assert.Equal(60.80m, detail.TaxAmount);
        Assert.Equal(0.00m, detail.LateFee);
        Assert.Equal(1276.80m, detail.TotalAmount);
        Assert.Equal(30, detail.BillDays.Count);

        var userBillsResp = await adminClient.GetAsync($"/api/bills/user/{_consumer1Id}");
        Assert.Equal(HttpStatusCode.OK, userBillsResp.StatusCode);
        var userBills = await userBillsResp.Content.ReadFromJsonAsync<List<BillDto>>(JsonOptions);
        Assert.NotNull(userBills);
        Assert.Equal(4, userBills.Count(b => b.BillingMonth == new DateOnly(2026, 11, 1)));

        var pdfResp = await adminClient.GetAsync($"/api/bills/{bill256Id}/pdf");
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
        var pdfBytes = await pdfResp.Content.ReadAsByteArrayAsync();
        Assert.True(pdfBytes.Length > 500);
        Assert.Equal("%PDF-", System.Text.Encoding.ASCII.GetString(pdfBytes, 0, 5));
    }

    [Fact]
    public async Task Authorization_And_Validation_EnforceScopeAndPeriodRules()
    {
        using var anonClient = _factory.CreateClient();
        var anonResp = await anonClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11"));
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        using var zoneAdminClient = await CreateAuthenticatedClientAsync("m062.zoneadmin@test.local", "TestPass@2026!");
        var zoneResp = await zoneAdminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11"));
        Assert.Equal(HttpStatusCode.Forbidden, zoneResp.StatusCode);

        using var consumerClient = await CreateAuthenticatedClientAsync("m062.consumer1@test.local", "TestPass@2026!");
        var consResp = await consumerClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11"));
        Assert.Equal(HttpStatusCode.Forbidden, consResp.StatusCode);

        using var adminClient = await CreateAuthenticatedClientAsync("m062.enterprise@test.local", "TestPass@2026!");

        // Current/incomplete month (Dec 2026 when utcNow is Dec 8, 2026) -> 400
        var currentMonthResp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-12"));
        Assert.Equal(HttpStatusCode.BadRequest, currentMonthResp.StatusCode);

        // Duplicate meter IDs -> 400
        var dupMetersResp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11", MeterIds: [_meter256Id, _meter256Id]));
        Assert.Equal(HttpStatusCode.BadRequest, dupMetersResp.StatusCode);

        // Empty MeterIds array -> 400
        var emptyMetersResp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11", MeterIds: []));
        Assert.Equal(HttpStatusCode.BadRequest, emptyMetersResp.StatusCode);

        // Generate a Zone 2 bill, then verify Zone 1 Admin and Consumer 1 cannot access its details or PDF
        var genZone2Resp = await adminClient.PostAsJsonAsync("/api/billing/generate", new GenerateBillsRequest("2026-11", MeterIds: [_meterZone2Id]));
        Assert.Equal(HttpStatusCode.OK, genZone2Resp.StatusCode);

        int zone2BillId;
        using (var scope = _factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            zone2BillId = await db.Bills.Where(b => b.MeterId == _meterZone2Id).Select(b => b.BillId).SingleAsync();
        }

        Assert.Equal(HttpStatusCode.NotFound, (await zoneAdminClient.GetAsync($"/api/bills/{zone2BillId}/details")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await zoneAdminClient.GetAsync($"/api/bills/{zone2BillId}/pdf")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await consumerClient.GetAsync($"/api/bills/{zone2BillId}/details")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await consumerClient.GetAsync($"/api/bills/{zone2BillId}/pdf")).StatusCode);
    }

    [Fact]
    public async Task ConcurrentGeneration_And_SystemActorExecution_PreserveSingleBillPerMeterMonth()
    {
        var task1 = Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var billingService = scope.ServiceProvider.GetRequiredService<IBillingService>();
            return await billingService.GenerateMonthlyBillsAsync(
                new GenerateBillsRequest("2026-11", MeterIds: [_meter256Id]),
                actorUserId: null);
        });

        var task2 = Task.Run(async () =>
        {
            using var scope = _factory.Services.CreateScope();
            var billingService = scope.ServiceProvider.GetRequiredService<IBillingService>();
            return await billingService.GenerateMonthlyBillsAsync(
                new GenerateBillsRequest("2026-11", MeterIds: [_meter256Id]),
                actorUserId: null);
        });

        var results = await Task.WhenAll(task1, task2);
        Assert.Equal(1, results.Sum(r => r.GeneratedCount));
        Assert.Equal(1, results.Sum(r => r.SkippedCount));

        using var verifyScope = _factory.Services.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var bills = await db.Bills.Where(b => b.MeterId == _meter256Id && b.BillingMonth == new DateOnly(2026, 11, 1)).ToListAsync();
        Assert.Single(bills);
        Assert.Single(await db.BusinessEvents.Where(e => e.EventId == $"bill-generated:{bills[0].BillId}").ToListAsync());

        var systemAudit = await db.AuditLogs.SingleAsync(a => a.Action == "Billing.GenerateBill" && a.Resource == $"Bill:{bills[0].BillId}");
        Assert.Null(systemAudit.UserId);
    }

    private async Task<HttpClient> CreateAuthenticatedClientAsync(string email, string password)
    {
        var client = _factory.CreateClient();
        var loginResp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.AccessToken);
        return client;
    }

    private async Task SeedTestDataAsync(IServiceProvider sp, MdmsDbContext dbContext)
    {
        var roleManager = sp.GetRequiredService<RoleManager<IdentityRole<int>>>();
        foreach (var roleName in MdmsRoles.All)
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole<int>(roleName));
            }
        }

        dbContext.EnterpriseSettings.Add(new EnterpriseSetting
        {
            TimeZone = "Asia/Kolkata",
            Currency = "INR",
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            DateFormat = "dd/MM/yyyy",
            AutoLogoutTimer = 30
        });

        var zone1 = new Zone { ZoneName = "M062 Zone 1", Location = "Loc 1", Pincode = "575001", Status = "Active" };
        var zone2 = new Zone { ZoneName = "M062 Zone 2", Location = "Loc 2", Pincode = "576101", Status = "Active" };
        dbContext.Zones.AddRange(zone1, zone2);
        await dbContext.SaveChangesAsync();
        _zone1Id = zone1.ZoneId;
        _zone2Id = zone2.ZoneId;

        var userManager = sp.GetRequiredService<UserManager<User>>();
        var roleService = sp.GetRequiredService<SingleRoleAssignmentService>();

        var enterpriseAdmin = await CreateUserAsync(userManager, roleService, "m062.enterprise@test.local", "Enterprise Admin", MdmsRoles.EnterpriseAdmin, null);
        var zoneAdmin = await CreateUserAsync(userManager, roleService, "m062.zoneadmin@test.local", "Zone 1 Admin", MdmsRoles.ZoneAdmin, _zone1Id);
        var consumer1 = await CreateUserAsync(userManager, roleService, "m062.consumer1@test.local", "Consumer One", MdmsRoles.Consumer, _zone1Id);
        var consumer2 = await CreateUserAsync(userManager, roleService, "m062.consumer2@test.local", "Consumer Two", MdmsRoles.Consumer, _zone2Id);

        _enterpriseAdminId = enterpriseAdmin.Id;
        _zone1AdminId = zoneAdmin.Id;
        _consumer1Id = consumer1.Id;
        _consumer2Id = consumer2.Id;

        var meters = new[]
        {
            new Meter { OwnerUserId = _consumer1Id, ZoneId = _zone1Id, MeterNumber = "M062-256", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumer1Id, ZoneId = _zone1Id, MeterNumber = "M062-SEC", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumer1Id, ZoneId = _zone1Id, MeterNumber = "M062-ZERO", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumer1Id, ZoneId = _zone1Id, MeterNumber = "M062-NEW", Status = "Active", InstalledDate = new DateOnly(2026, 11, 25) },
            new Meter { OwnerUserId = _consumer1Id, ZoneId = _zone1Id, MeterNumber = "M062-DEACT", Status = "Deactivated", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumer2Id, ZoneId = _zone2Id, MeterNumber = "M062-Z2", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) }
        };
        dbContext.Meters.AddRange(meters);
        await dbContext.SaveChangesAsync();

        _meter256Id = meters[0].MeterId;
        _meterSecondForConsumer1Id = meters[1].MeterId;
        _meterZeroUsageId = meters[2].MeterId;
        _meterNewNoReadingsId = meters[3].MeterId;
        _meterDeactivatedHistoricalId = meters[4].MeterId;
        _meterZone2Id = meters[5].MeterId;

        dbContext.MeterReadings.AddRange(
            // Oct 2026 reading for 256-meter (for historical Fixed-mode test)
            new MeterReading { MeterId = _meter256Id, ReadingTime = new DateTime(2026, 10, 15, 6, 0, 0, DateTimeKind.Utc), ReadingValue = 1000m, Consumption = 50.000000m, Source = "SmartMeter" },
            // Nov 2026 readings totaling exactly 256.000000 kWh across Nov 1 and Nov 2
            new MeterReading { MeterId = _meter256Id, ReadingTime = new DateTime(2026, 11, 1, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 1150m, Consumption = 150.000000m, Source = "SmartMeter" },
            new MeterReading { MeterId = _meter256Id, ReadingTime = new DateTime(2026, 11, 2, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 1256m, Consumption = 106.000000m, Source = "SmartMeter" },
            // Consumer 1 second meter
            new MeterReading { MeterId = _meterSecondForConsumer1Id, ReadingTime = new DateTime(2026, 11, 5, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 540m, Consumption = 40.000000m, Source = "SmartMeter" },
            // Valid zero consumption
            new MeterReading { MeterId = _meterZeroUsageId, ReadingTime = new DateTime(2026, 11, 10, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 200m, Consumption = 0.000000m, Source = "SmartMeter" },
            // Deactivated meter with Nov historical consumption
            new MeterReading { MeterId = _meterDeactivatedHistoricalId, ReadingTime = new DateTime(2026, 11, 3, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 300m, Consumption = 100.000000m, Source = "SmartMeter" },
            // Zone 2 meter
            new MeterReading { MeterId = _meterZone2Id, ReadingTime = new DateTime(2026, 11, 8, 10, 0, 0, DateTimeKind.Utc), ReadingValue = 180m, Consumption = 80.000000m, Source = "SmartMeter" }
        );

        await dbContext.SaveChangesAsync();
    }

    private static async Task<User> CreateUserAsync(
        UserManager<User> userManager,
        SingleRoleAssignmentService roleService,
        string email,
        string fullName,
        string role,
        int? zoneId)
    {
        var user = new User
        {
            UserName = email,
            Email = email,
            FullName = fullName,
            Status = "Active",
            ZoneId = zoneId,
            EmailConfirmed = true
        };
        var createResult = await userManager.CreateAsync(user, "TestPass@2026!");
        Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(e => e.Description)));
        await roleService.SetSingleRoleAsync(user, role);
        return user;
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
        private readonly DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
    }
}
