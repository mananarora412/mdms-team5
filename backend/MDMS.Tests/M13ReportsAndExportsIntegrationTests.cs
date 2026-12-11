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
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MDMS.Tests;

public sealed class M13WebAppFixture : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m13_test_{Guid.NewGuid():N}";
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

        await CreateTestDatabaseAsync(baseConnectionString, _testDatabaseName);

        Factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webHost =>
        {
            webHost.ConfigureLogging(logging => logging.ClearProviders().AddConsole());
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

    private static async Task CreateTestDatabaseAsync(string baseConnectionString, string databaseName)
    {
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = "postgres",
            Pooling = false
        };
        await using var connection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{databaseName}\";", connection);
        await command.ExecuteNonQueryAsync();
    }
}

public class M13ReportsAndExportsIntegrationTests(M13WebAppFixture fixture)
    : IClassFixture<M13WebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task M13_ZoneAndComparisonReports_CsvAndPdfExports_MatchApiAndEnforceScope()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneAdmins = await GetSeededUsersByRoleAsync(MdmsRoles.ZoneAdmin);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);

        var entToken = await LoginAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var zoneAdmin1 = zoneAdmins[0];
        var zoneAdmin2 = zoneAdmins.First(z => z.ZoneId != zoneAdmin1.ZoneId);
        var zone1Token = await LoginAsync(zoneAdmin1.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        var ownZoneId = zoneAdmin1.ZoneId!.Value;
        var foreignZoneId = zoneAdmin2.ZoneId!.Value;

        // Zone usage JSON vs CSV & PDF
        using var jsonReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/zone-usage?zoneId={ownZoneId}&from=2026-11-01&to=2026-11-15",
            zone1Token);
        var jsonResp = await fixture.Client.SendAsync(jsonReq);
        Assert.Equal(HttpStatusCode.OK, jsonResp.StatusCode);
        var zoneReport = await jsonResp.Content.ReadFromJsonAsync<ZoneUsageReportDto>(JsonOptions);
        Assert.NotNull(zoneReport);

        using var csvReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/zone-usage/export?zoneId={ownZoneId}&from=2026-11-01&to=2026-11-15&format=csv",
            zone1Token);
        var csvResp = await fixture.Client.SendAsync(csvReq);
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        Assert.Equal("text/csv", csvResp.Content.Headers.ContentType?.MediaType);
        Assert.Contains(".csv", csvResp.Content.Headers.ContentDisposition?.FileNameStar ?? csvResp.Content.Headers.ContentDisposition?.FileName ?? string.Empty);
        var csvBody = await csvResp.Content.ReadAsStringAsync();
        Assert.Contains("MeterNumber,OwnerName,Status", csvBody);
        Assert.Equal(zoneReport!.MeterCount + 1, csvBody.Split('\n', StringSplitOptions.RemoveEmptyEntries).Length);

        using var pdfReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/zone-usage/export?zoneId={ownZoneId}&from=2026-11-01&to=2026-11-15&format=pdf",
            zone1Token);
        var pdfResp = await fixture.Client.SendAsync(pdfReq);
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        Assert.Equal("application/pdf", pdfResp.Content.Headers.ContentType?.MediaType);
        AssertPdfHeader(await pdfResp.Content.ReadAsByteArrayAsync());

        // Cross-zone & consumer forbidden
        using var foreignReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/zone-usage/export?zoneId={foreignZoneId}&format=csv",
            zone1Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(foreignReq)).StatusCode);

        using var consumerZoneReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/zone-usage/export?zoneId={ownZoneId}&format=csv",
            consumerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(consumerZoneReq)).StatusCode);

        // Enterprise zone comparison CSV & PDF
        using var compCsvReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            "/api/reports/zone-comparison/export?timeRange=Month&format=csv",
            entToken);
        var compCsvResp = await fixture.Client.SendAsync(compCsvReq);
        Assert.Equal(HttpStatusCode.OK, compCsvResp.StatusCode);
        Assert.Contains("ZoneId,ZoneName,Status", await compCsvResp.Content.ReadAsStringAsync());

        using var compPdfReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            "/api/reports/zone-comparison/export?timeRange=Month&format=pdf",
            entToken);
        var compPdfResp = await fixture.Client.SendAsync(compPdfReq);
        Assert.Equal(HttpStatusCode.OK, compPdfResp.StatusCode);
        AssertPdfHeader(await compPdfResp.Content.ReadAsByteArrayAsync());

        // ZoneAdmin forbidden on zone-comparison export
        using var zoneCompForbidden = CreateAuthorizedRequest(
            HttpMethod.Get,
            "/api/reports/zone-comparison/export?format=csv",
            zone1Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(zoneCompForbidden)).StatusCode);

        // Invalid format -> 400
        using var badFormatReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            "/api/reports/zone-comparison/export?format=xlsx",
            entToken);
        Assert.Equal(HttpStatusCode.BadRequest, (await fixture.Client.SendAsync(badFormatReq)).StatusCode);
    }

    [Fact]
    public async Task M13_MeterUsageReport_And_Exports_MatchAnalyticsAndEnforceScope()
    {
        var zoneAdmins = await GetSeededUsersByRoleAsync(MdmsRoles.ZoneAdmin);
        var zoneAdmin1 = zoneAdmins[0];
        var zoneAdmin2 = zoneAdmins.First(z => z.ZoneId != zoneAdmin1.ZoneId);

        int ownMeterId;
        int foreignMeterId;
        string ownConsumerEmail;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var ownMeter = await db.Meters.Include(m => m.User)
                .Where(m => m.ZoneId == zoneAdmin1.ZoneId)
                .OrderBy(m => m.MeterId)
                .FirstAsync();
            ownMeterId = ownMeter.MeterId;
            ownConsumerEmail = ownMeter.User.Email!;

            var foreignMeter = await db.Meters
                .Where(m => m.ZoneId == zoneAdmin2.ZoneId)
                .OrderBy(m => m.MeterId)
                .FirstAsync();
            foreignMeterId = foreignMeter.MeterId;
        }

        var consumerToken = await LoginAsync(ownConsumerEmail, M03AuthWebAppFixture.SeedPassword);
        var zone1Token = await LoginAsync(zoneAdmin1.Email!, M03AuthWebAppFixture.SeedPassword);

        // Consumer can view and export own meter report
        using var reportReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/meter-usage?meterId={ownMeterId}&from=2026-11-01&to=2026-11-10",
            consumerToken);
        var reportResp = await fixture.Client.SendAsync(reportReq);
        Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);
        var report = await reportResp.Content.ReadFromJsonAsync<MeterUsageReportDto>(JsonOptions);
        Assert.NotNull(report);
        Assert.Equal(ownMeterId, report!.MeterId);
        Assert.True(report.ReadingCount > 0);

        // Verify total matches analytics endpoint for same meter and period
        using var analyticsReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/analytics/consumption?scope=meter&scopeId={ownMeterId}&timeRange=Week&granularity=daily&from=2026-11-01&to=2026-11-10",
            consumerToken);
        var analyticsResp = await fixture.Client.SendAsync(analyticsReq);
        Assert.Equal(HttpStatusCode.OK, analyticsResp.StatusCode);
        var analytics = await analyticsResp.Content.ReadFromJsonAsync<ChartSeriesDto>(JsonOptions);
        Assert.Equal(analytics!.TotalCurrentKwh, report.TotalConsumptionKwh);

        // Export CSV & PDF
        using var csvReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/meter-usage/export?meterId={ownMeterId}&from=2026-11-01&to=2026-11-10&format=csv",
            consumerToken);
        var csvResp = await fixture.Client.SendAsync(csvReq);
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        Assert.Contains("ReadingId,ReadingTimeUtc,ReadingValue,ConsumptionKwh", await csvResp.Content.ReadAsStringAsync());

        using var pdfReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/meter-usage/export?meterId={ownMeterId}&from=2026-11-01&to=2026-11-10&format=pdf",
            zone1Token);
        var pdfResp = await fixture.Client.SendAsync(pdfReq);
        Assert.Equal(HttpStatusCode.OK, pdfResp.StatusCode);
        AssertPdfHeader(await pdfResp.Content.ReadAsByteArrayAsync());

        // Consumer & ZoneAdmin forbidden on foreign meter
        using var consumerForeignReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/meter-usage?meterId={foreignMeterId}",
            consumerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(consumerForeignReq)).StatusCode);

        using var zoneForeignReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/reports/meter-usage/export?meterId={foreignMeterId}&format=pdf",
            zone1Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(zoneForeignReq)).StatusCode);

        // Non-existent meter -> 404
        using var missingReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            "/api/reports/meter-usage?meterId=999999",
            zone1Token);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client.SendAsync(missingReq)).StatusCode);
    }

    [Fact]
    public async Task M13_BillPdfDownload_RendersPersistedBillAndEnforcesAuthorization()
    {
        int ownBillId;
        int foreignBillId;
        int foreignUserId;
        string consumerEmail;

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var firstBill = await db.Bills.Include(b => b.User).OrderBy(b => b.BillId).FirstAsync();
            ownBillId = firstBill.BillId;
            consumerEmail = firstBill.User.Email!;

            var otherBill = await db.Bills
                .Where(b => b.UserId != firstBill.UserId)
                .OrderBy(b => b.BillId)
                .FirstAsync();
            foreignBillId = otherBill.BillId;
            foreignUserId = otherBill.UserId;
        }

        var consumerToken = await LoginAsync(consumerEmail, M03AuthWebAppFixture.SeedPassword);

        using var billPdfReq = CreateAuthorizedRequest(HttpMethod.Get, $"/api/bills/{ownBillId}/pdf", consumerToken);
        var billPdfResp = await fixture.Client.SendAsync(billPdfReq);
        Assert.Equal(HttpStatusCode.OK, billPdfResp.StatusCode);
        Assert.Equal("application/pdf", billPdfResp.Content.Headers.ContentType?.MediaType);
        var disposition = billPdfResp.Content.Headers.ContentDisposition?.FileNameStar
            ?? billPdfResp.Content.Headers.ContentDisposition?.FileName
            ?? string.Empty;
        Assert.Contains($"bill-{ownBillId}", disposition);
        AssertPdfHeader(await billPdfResp.Content.ReadAsByteArrayAsync());

        // Consumer cannot download another user's bill PDF (404 when hidden by scope, 403 when foreign userId is passed)
        using var foreignBillReq = CreateAuthorizedRequest(HttpMethod.Get, $"/api/bills/{foreignBillId}/pdf", consumerToken);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client.SendAsync(foreignBillReq)).StatusCode);

        using var foreignUserBillReq = CreateAuthorizedRequest(HttpMethod.Get, $"/api/bills/{foreignBillId}/pdf?userId={foreignUserId}", consumerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(foreignUserBillReq)).StatusCode);

        // Missing bill -> 404
        using var missingBillReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/bills/999999/pdf", consumerToken);
        Assert.Equal(HttpStatusCode.NotFound, (await fixture.Client.SendAsync(missingBillReq)).StatusCode);
    }

    [Fact]
    public async Task M13_AuditExports_ExportFullFilteredDataset_ProtectFormulaInjection_AndEnforceEnterpriseOnly()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var entToken = await LoginAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var zoneToken = await LoginAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        // Seed >10 audit entries with a formula-injection payload in Resource to test:
        // 1) full filtered export beyond page 1 (default PageSize=10)
        // 2) CSV formula injection protection
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            for (var i = 0; i < 15; i++)
            {
                db.AuditLogs.Add(new AuditLog
                {
                    UserId = enterpriseAdmin.Id,
                    Action = "M13.ExportTest",
                    Resource = i == 0 ? "=CMD('calc')" : $"M13Resource:{i}",
                    Status = "Success",
                    Timestamp = DateTime.UtcNow.AddMinutes(-i)
                });
            }
            await db.SaveChangesAsync();
        }

        // Non-enterprise forbidden
        using var zoneReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/auditlogs/export?format=csv", zoneToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(zoneReq)).StatusCode);

        // CSV export with action filter returns all 15 rows (ignoring page=1&pageSize=5) and neutralizes '='
        using var csvReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            "/api/auditlogs/export?action=M13.ExportTest&page=1&pageSize=5&format=csv",
            entToken);
        var csvResp = await fixture.Client.SendAsync(csvReq);
        Assert.Equal(HttpStatusCode.OK, csvResp.StatusCode);
        Assert.Equal("text/csv", csvResp.Content.Headers.ContentType?.MediaType);
        var csvText = await csvResp.Content.ReadAsStringAsync();
        var lines = csvText.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        Assert.Equal(16, lines.Length); // 1 header + 15 data rows
        Assert.Contains("'=CMD('calc')", csvText);
        Assert.DoesNotContain("Details", lines[0]);

        // PDF export with empty filter match returns valid PDF with empty state
        using var emptyPdfReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            "/api/auditlogs/export?action=NonExistentActionM13&format=pdf",
            entToken);
        var emptyPdfResp = await fixture.Client.SendAsync(emptyPdfReq);
        Assert.Equal(HttpStatusCode.OK, emptyPdfResp.StatusCode);
        Assert.Equal("application/pdf", emptyPdfResp.Content.Headers.ContentType?.MediaType);
        AssertPdfHeader(await emptyPdfResp.Content.ReadAsByteArrayAsync());
    }

    private static void AssertPdfHeader(byte[] bytes)
    {
        Assert.True(bytes.Length > 100, "PDF output should be non-empty.");
        var header = Encoding.ASCII.GetString(bytes, 0, 5);
        Assert.Equal("%PDF-", header);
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
