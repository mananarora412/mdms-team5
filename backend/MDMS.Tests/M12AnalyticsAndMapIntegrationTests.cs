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

public sealed class M12WebAppFixture : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m12_test_{Guid.NewGuid():N}";
    public string TestConnectionString { get; private set; } = string.Empty;
    public CapturingEmailService EmailService { get; } = new();
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        TestConnectionString = builder.ConnectionString;

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webHost =>
        {
            webHost.UseEnvironment("Development");
            webHost.UseSetting("ConnectionStrings:DefaultConnection", TestConnectionString);
            webHost.UseSetting("Jwt:Issuer", M03AuthWebAppFixture.TestIssuer);
            webHost.UseSetting("Jwt:Audience", M03AuthWebAppFixture.TestAudience);
            webHost.UseSetting("Jwt:SigningKey", M03AuthWebAppFixture.TestSigningKey);
            webHost.UseSetting("Jwt:AccessTokenLifetimeMinutes", "30");
            webHost.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            webHost.UseSetting("AuthRateLimiting:LoginPermitLimit", "100");
            webHost.UseSetting("AuthRateLimiting:LoginWindowSeconds", "60");
            webHost.UseSetting("FrontendUrls:ReactBaseUrl", "http://localhost:5173");
            webHost.UseSetting("FrontendUrls:RazorBaseUrl", "https://localhost:7180");
            webHost.UseSetting("FrontendUrls:DefaultClient", "React");

            webHost.ConfigureServices(services =>
            {
                services.RemoveAll<IEmailService>();
                services.AddSingleton<IEmailService>(EmailService);
            });
        });

        Client = Factory.CreateClient();

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
        await db.Database.MigrateAsync();
        await MdmsDbSeeder.SeedAsync(db, userManager, roleService, M03AuthWebAppFixture.SeedPassword);
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();
        NpgsqlConnection.ClearAllPools();

        var builder = new NpgsqlConnectionStringBuilder(TestConnectionString)
        {
            Database = "postgres",
            Pooling = false
        };
        await using var conn = new NpgsqlConnection(builder.ConnectionString);
        await conn.OpenAsync();
        await using (var terminateCmd = new NpgsqlCommand(
            $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{_testDatabaseName}' AND pid <> pg_backend_pid();",
            conn))
        {
            await terminateCmd.ExecuteNonQueryAsync();
        }

        await using (var dropCmd = new NpgsqlCommand(
            $"DROP DATABASE IF EXISTS \"{_testDatabaseName}\";",
            conn))
        {
            await dropCmd.ExecuteNonQueryAsync();
        }
    }

    private static string ResolveBaseConnectionString()
    {
        var env = Environment.GetEnvironmentVariable("MDMS_TEST_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(env)) return env;

        var config = new ConfigurationBuilder()
            .AddUserSecrets<Program>(optional: true)
            .AddEnvironmentVariables()
            .Build();

        return config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No PostgreSQL connection string found for integration tests.");
    }
}

public class M12AnalyticsAndMapIntegrationTests(M12WebAppFixture fixture)
    : IClassFixture<M12WebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task M12_ConsumptionAnalytics_Buckets_Boundaries_MissingData_And_NoDoubleCounting()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var entToken = await LoginAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        // Create an isolated consumer + meter with deterministic readings to verify exact totals,
        // IST boundaries, missing-data buckets, and hourly/daily rollup deduplication.
        int zoneId;
        int consumerId;
        int meterId;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

            var zone = await db.Zones.OrderBy(z => z.ZoneId).FirstAsync();
            zoneId = zone.ZoneId;

            var consumer = new User
            {
                FullName = "M12 Analytics Consumer",
                Email = "m12.analytics.consumer@example.com",
                UserName = "m12.analytics.consumer@example.com",
                ZoneId = zoneId,
                Status = "Active",
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            var createResult = await userManager.CreateAsync(consumer, M03AuthWebAppFixture.SeedPassword);
            Assert.True(createResult.Succeeded);
            await roleService.SetSingleRoleAsync(consumer, MdmsRoles.Consumer);
            consumerId = consumer.Id;

            var meter = new Meter
            {
                MeterNumber = "MTR-M12-FIX-001",
                OwnerUserId = consumerId,
                ZoneId = zoneId,
                Status = "Active",
                InstalledDate = new DateOnly(2025, 1, 1),
                TariffCategory = "Residential",
                LastReading = 100m
            };
            db.Meters.Add(meter);
            await db.SaveChangesAsync();
            meterId = meter.MeterId;

            // Target Day in IST: 2026-06-15
            // IST 2026-06-15 00:00 = UTC 2026-06-14 18:30
            // IST 2026-06-15 10:00 = UTC 2026-06-15 04:30
            // IST 2026-06-15 23:00 = UTC 2026-06-15 17:30
            // Plus a duplicate daily rollup at UTC 2026-06-15 23:59 (should be deduplicated!)
            db.MeterReadings.AddRange(
                new MeterReading
                {
                    MeterId = meterId,
                    ReadingTime = new DateTime(2026, 6, 14, 18, 30, 0, DateTimeKind.Utc), // 00:00 IST on 2026-06-15
                    ReadingValue = 101.5m,
                    Consumption = 1.50m,
                    Source = "SmartMeter"
                },
                new MeterReading
                {
                    MeterId = meterId,
                    ReadingTime = new DateTime(2026, 6, 15, 4, 30, 0, DateTimeKind.Utc), // 10:00 IST on 2026-06-15
                    ReadingValue = 104.75m,
                    Consumption = 3.25m,
                    Source = "SmartMeter"
                },
                new MeterReading
                {
                    MeterId = meterId,
                    ReadingTime = new DateTime(2026, 6, 15, 17, 30, 0, DateTimeKind.Utc), // 23:00 IST on 2026-06-15
                    ReadingValue = 106.0m,
                    Consumption = 1.25m,
                    Source = "SmartMeter"
                },
                new MeterReading
                {
                    MeterId = meterId,
                    ReadingTime = new DateTime(2026, 6, 15, 23, 59, 0, DateTimeKind.Utc), // Daily rollup on same UTC day -> must NOT double count!
                    ReadingValue = 106.0m,
                    Consumption = 6.00m,
                    Source = "SmartMeter",
                    Notes = "Scheduled AMI daily rollup"
                },
                // Another day: 2026-06-20 (daily only, no hourly readings -> must be kept!)
                new MeterReading
                {
                    MeterId = meterId,
                    ReadingTime = new DateTime(2026, 6, 20, 12, 0, 0, DateTimeKind.Utc), // 17:30 IST on 2026-06-20
                    ReadingValue = 116.0m,
                    Consumption = 10.00m,
                    Source = "SmartMeter",
                    Notes = "Scheduled AMI daily rollup"
                });
            await db.SaveChangesAsync();
        }

        // 1. Day -> 24 hourly buckets on 2026-06-15
        using (var req = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=meter&scopeId={meterId}&timeRange=Day&from=2026-06-15&to=2026-06-15",
            entToken))
        {
            var resp = await fixture.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var daySeries = await resp.Content.ReadFromJsonAsync<ChartSeriesDto>(JsonOptions);
            Assert.NotNull(daySeries);
            Assert.Equal("hourly", daySeries!.Granularity);
            Assert.Equal(24, daySeries.Points.Count);
            Assert.Equal("00:00", daySeries.Points[0].Label);
            Assert.Equal(1.50m, daySeries.Points[0].CurrentKwh);
            Assert.True(daySeries.Points[0].HasData);
            Assert.Equal(0m, daySeries.Points[1].CurrentKwh);
            Assert.False(daySeries.Points[1].HasData);
            Assert.Equal(3.25m, daySeries.Points[10].CurrentKwh);
            Assert.Equal(1.25m, daySeries.Points[23].CurrentKwh);
            Assert.Equal(6.00m, daySeries.TotalCurrentKwh); // Deduplicated: not 12.00m!
            Assert.Equal("10:00", daySeries.PeakLabel);
            Assert.Equal(3.25m, daySeries.PeakKwh);
        }

        // 2. Week -> 7 daily buckets (2026-06-15..2026-06-21)
        using (var req = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=meter&scopeId={meterId}&timeRange=Week&from=2026-06-15&to=2026-06-21",
            entToken))
        {
            var resp = await fixture.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var weekSeries = await resp.Content.ReadFromJsonAsync<ChartSeriesDto>(JsonOptions);
            Assert.NotNull(weekSeries);
            Assert.Equal("daily", weekSeries!.Granularity);
            Assert.Equal(7, weekSeries.Points.Count);
            Assert.Equal(6.00m, weekSeries.Points[0].CurrentKwh); // Jun 15 (deduped)
            Assert.False(weekSeries.Points[1].HasData); // Jun 16 missing
            Assert.Equal(10.00m, weekSeries.Points[5].CurrentKwh); // Jun 20
            Assert.Equal(16.00m, weekSeries.TotalCurrentKwh);
        }

        // 3. Month -> weeks 1-5 (2026-06-01..2026-06-30)
        using (var req = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=meter&scopeId={meterId}&timeRange=Month&from=2026-06-01&to=2026-06-30",
            entToken))
        {
            var resp = await fixture.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var monthSeries = await resp.Content.ReadFromJsonAsync<ChartSeriesDto>(JsonOptions);
            Assert.NotNull(monthSeries);
            Assert.Equal("weekly", monthSeries!.Granularity);
            Assert.Equal(5, monthSeries.Points.Count);
            Assert.Equal("Week 1", monthSeries.Points[0].Label);
            Assert.Equal("Week 5", monthSeries.Points[4].Label);
            Assert.False(monthSeries.Points[0].HasData);
            Assert.Equal(16.00m, monthSeries.Points[2].CurrentKwh); // Jun 15..21 falls in Week 3
            Assert.Equal(16.00m, monthSeries.TotalCurrentKwh);
        }

        // 4. Year -> 12 monthly buckets (2026-01-01..2026-12-31)
        using (var req = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=meter&scopeId={meterId}&timeRange=Year&from=2026-01-01&to=2026-12-31",
            entToken))
        {
            var resp = await fixture.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var yearSeries = await resp.Content.ReadFromJsonAsync<ChartSeriesDto>(JsonOptions);
            Assert.NotNull(yearSeries);
            Assert.Equal("monthly", yearSeries!.Granularity);
            Assert.Equal(12, yearSeries.Points.Count);
            Assert.Equal(16.00m, yearSeries.Points[5].CurrentKwh); // Jun 2026
            Assert.False(yearSeries.Points[0].HasData); // Jan 2026 empty
            Assert.Equal(16.00m, yearSeries.TotalCurrentKwh);
        }

        // 5. Empty dataset -> 24/7/5/12 zeroed buckets with HasData = false
        using (var req = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=meter&scopeId={meterId}&timeRange=Week&from=2024-01-01&to=2024-01-07",
            entToken))
        {
            var resp = await fixture.Client.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var emptySeries = await resp.Content.ReadFromJsonAsync<ChartSeriesDto>(JsonOptions);
            Assert.NotNull(emptySeries);
            Assert.False(emptySeries!.HasData);
            Assert.Equal(0m, emptySeries.TotalCurrentKwh);
            Assert.Null(emptySeries.PeakLabel);
            Assert.Null(emptySeries.PeakKwh);
            Assert.Equal(7, emptySeries.Points.Count);
        }

        // 6. Invalid input -> 400 ValidationProblemDetails
        using (var req = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=invalid&scopeId={meterId}",
            entToken))
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await fixture.Client.SendAsync(req)).StatusCode);
        }

        using (var req = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=meter&scopeId={meterId}&from=2026-06-20&to=2026-06-15",
            entToken))
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await fixture.Client.SendAsync(req)).StatusCode);
        }
    }

    [Fact]
    public async Task M12_MeterLifecycleAnalytics_HandlesInstallationYear_Deactivation_Reactivation_And_Auth()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneAdmins = await GetSeededUsersByRoleAsync(MdmsRoles.ZoneAdmin);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);

        var entToken = await LoginAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var zoneAdmin1 = zoneAdmins[0];
        var zoneAdmin2 = zoneAdmins.First(z => z.ZoneId != zoneAdmin1.ZoneId);
        var zone1Token = await LoginAsync(zoneAdmin1.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        int testZoneId = zoneAdmin1.ZoneId!.Value;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var zoneConsumer = await db.Users.FirstAsync(u =>
                u.ZoneId == testZoneId &&
                db.UserRoles.Any(ur => ur.UserId == u.Id && db.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)));

            // Meter A: Installed 2024, deactivated in 2025, reactivated in 2026 (currently Active)
            var meterA = new Meter
            {
                MeterNumber = "MTR-M12-LIFE-A",
                OwnerUserId = zoneConsumer.Id,
                ZoneId = testZoneId,
                Status = "Active",
                InstalledDate = new DateOnly(2024, 3, 10),
                LastReading = 10m
            };

            // Meter B: Installed 2026 (did NOT exist in 2025)
            var meterB = new Meter
            {
                MeterNumber = "MTR-M12-LIFE-B",
                OwnerUserId = zoneConsumer.Id,
                ZoneId = testZoneId,
                Status = "Active",
                InstalledDate = new DateOnly(2026, 2, 1),
                LastReading = 5m
            };

            db.Meters.AddRange(meterA, meterB);
            await db.SaveChangesAsync();

            db.AuditLogs.AddRange(
                new AuditLog
                {
                    UserId = enterpriseAdmin.Id,
                    Action = "Meter.Deactivate",
                    Resource = $"Meter:{meterA.MeterId}",
                    Status = "Success",
                    Timestamp = new DateTime(2025, 7, 1, 10, 0, 0, DateTimeKind.Utc)
                },
                new AuditLog
                {
                    UserId = enterpriseAdmin.Id,
                    Action = "Meter.Activate",
                    Resource = $"Meter:{meterA.MeterId}",
                    Status = "Success",
                    Timestamp = new DateTime(2026, 4, 15, 10, 0, 0, DateTimeKind.Utc)
                });
            await db.SaveChangesAsync();
        }

        // Snapshot 2025: Meter A was Deactivated; Meter B did not exist yet!
        using var req2025 = CreateAuthorizedRequest(HttpMethod.Get, $"/api/analytics/meter-status?year=2025&zoneId={testZoneId}", entToken);
        var resp2025 = await fixture.Client.SendAsync(req2025);
        Assert.Equal(HttpStatusCode.OK, resp2025.StatusCode);
        var dto2025 = await resp2025.Content.ReadFromJsonAsync<MeterLifecycleAnalyticsDto>(JsonOptions);
        Assert.NotNull(dto2025);

        // Snapshot 2026: Meter A is Reactivated (Active), Meter B is installed (Active)
        using var req2026 = CreateAuthorizedRequest(HttpMethod.Get, $"/api/analytics/meter-status?year=2026&zoneId={testZoneId}", zone1Token);
        var resp2026 = await fixture.Client.SendAsync(req2026);
        Assert.Equal(HttpStatusCode.OK, resp2026.StatusCode);
        var dto2026 = await resp2026.Content.ReadFromJsonAsync<MeterLifecycleAnalyticsDto>(JsonOptions);
        Assert.NotNull(dto2026);

        int seededInstalledIn2026;
        int seededActiveIn2026;
        int seededDeactivatedIn2026;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var seeded2026 = await db.Meters
                .Where(m =>
                    m.ZoneId == testZoneId &&
                    m.MeterNumber != "MTR-M12-LIFE-A" &&
                    m.MeterNumber != "MTR-M12-LIFE-B" &&
                    m.InstalledDate != null &&
                    m.InstalledDate.Value.Year == 2026)
                .Select(m => m.Status)
                .ToListAsync();
            seededInstalledIn2026 = seeded2026.Count;
            seededActiveIn2026 = seeded2026.Count(s => s == "Active");
            seededDeactivatedIn2026 = seeded2026.Count(s => s == "Deactivated");
        }

        Assert.Equal(dto2025!.TotalMeters + 1 + seededInstalledIn2026, dto2026!.TotalMeters); // Meter B + seeded 2026 meters
        Assert.True(dto2025.DeactivatedMeters >= 1);
        Assert.Equal(dto2025.DeactivatedMeters - 1 + seededDeactivatedIn2026, dto2026.DeactivatedMeters); // Meter A reactivated + any seeded 2026 deactivated
        Assert.Equal(dto2025.ActiveMeters + 2 + seededActiveIn2026, dto2026.ActiveMeters); // Meter A reactivated + Meter B + seeded 2026 active
        Assert.Contains("MeterStatusHistories", dto2026.SemanticsNote);

        // Authorization checks
        using var crossZoneReq = CreateAuthorizedRequest(HttpMethod.Get, $"/api/analytics/meter-status?year=2026&zoneId={zoneAdmin2.ZoneId}", zone1Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(crossZoneReq)).StatusCode);

        using var consumerReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/analytics/meter-status?year=2026", consumerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(consumerReq)).StatusCode);
    }

    [Fact]
    public async Task M12_EnterpriseMapSummary_ReturnsAccurateZoneMetrics_AndEnforcesEnterpriseOnly()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);

        var entToken = await LoginAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var zoneToken = await LoginAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        // Non-enterprise roles forbidden
        using (var req = CreateAuthorizedRequest(HttpMethod.Get, "/api/dashboards/enterprise/map", zoneToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(req)).StatusCode);
        }

        using (var req = CreateAuthorizedRequest(HttpMethod.Get, "/api/dashboards/enterprise/map", consumerToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(req)).StatusCode);
        }

        using var entReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/dashboards/enterprise/map", entToken);
        var resp = await fixture.Client.SendAsync(entReq);
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var map = await resp.Content.ReadFromJsonAsync<EnterpriseMapSummaryDto>(JsonOptions);
        Assert.NotNull(map);
        Assert.Equal("kWh", map!.Unit);
        Assert.True(map.Zones.Count >= 4);

        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        foreach (var zoneItem in map.Zones)
        {
            Assert.NotNull(zoneItem.Latitude);
            Assert.NotNull(zoneItem.Longitude);

            var expectedUsers = await db.Users.CountAsync(u => u.ZoneId == zoneItem.ZoneId);
            var expectedCritical = await db.Alerts.CountAsync(a =>
                a.ZoneId == zoneItem.ZoneId && a.Severity == "Critical" && a.Status != "Resolved");
            var expectedMeters = await db.Meters.CountAsync(m => m.ZoneId == zoneItem.ZoneId);

            Assert.Equal(expectedUsers, zoneItem.UserCount);
            Assert.Equal(expectedCritical, zoneItem.CriticalAlertCount);
            Assert.Equal(expectedMeters, zoneItem.MeterCount);
            Assert.True(zoneItem.CustomerCount <= zoneItem.UserCount);
        }
    }

    private async Task<User> GetSeededUserByRoleAsync(string roleName) =>
        (await GetSeededUsersByRoleAsync(roleName)).First();

    private async Task<List<User>> GetSeededUsersByRoleAsync(string roleName)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        return await db.Users
            .AsNoTracking()
            .Where(u => db.UserRoles.Any(ur =>
                ur.UserId == u.Id &&
                db.Roles.Any(r => r.Id == ur.RoleId && r.Name == roleName)))
            .OrderBy(u => u.Id)
            .ToListAsync();
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var resp = await fixture.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var login = await resp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        return login!.AccessToken;
    }

    private static HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
