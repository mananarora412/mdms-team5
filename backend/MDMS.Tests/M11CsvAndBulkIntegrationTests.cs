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

public sealed class M11WebAppFixture : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m11_test_{Guid.NewGuid():N}";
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

public class M11CsvAndBulkIntegrationTests(M11WebAppFixture fixture)
    : IClassFixture<M11WebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task M11_Templates_And_CustomerPreview_HaveNoWrites_AndEnforcePermissions()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneToken = await LoginAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var entToken = await LoginAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        // Template downloads
        using var custTplReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/imports/customers/template", zoneToken);
        var custTplResp = await fixture.Client.SendAsync(custTplReq);
        Assert.Equal(HttpStatusCode.OK, custTplResp.StatusCode);
        Assert.Equal("text/csv", custTplResp.Content.Headers.ContentType?.MediaType);
        Assert.Contains("FullName,Email,Phone", await custTplResp.Content.ReadAsStringAsync());

        using var meterTplReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/imports/meters/template", zoneToken);
        var meterTplResp = await fixture.Client.SendAsync(meterTplReq);
        Assert.Equal(HttpStatusCode.OK, meterTplResp.StatusCode);
        Assert.Contains("MeterNumber,OwnerEmail,Address,InstalledDate,TariffCategory,Status,LastReading",
            await meterTplResp.Content.ReadAsStringAsync());

        // EnterpriseAdmin forbidden from customer import preview
        var validCsv = "FullName,Email,Phone\nTest User,test.preview.ent@example.com,9998887776\n";
        using var entPreviewReq = CreateCsvUploadRequest("/api/imports/customers/preview", entToken, "customers.csv", validCsv);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(entPreviewReq)).StatusCode);

        // Non-CSV rejected
        using var badExtReq = CreateCsvUploadRequest("/api/imports/customers/preview", zoneToken, "customers.txt", validCsv);
        Assert.Equal(HttpStatusCode.BadRequest, (await fixture.Client.SendAsync(badExtReq)).StatusCode);

        // Preview with valid + invalid rows writes nothing to DB
        int userCountBefore;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            userCountBefore = await scope.ServiceProvider.GetRequiredService<MdmsDbContext>().Users.CountAsync();
        }

        var mixedCsv =
            "FullName,Email,Phone\n" +
            "Alice Preview,alice.preview.m11@example.com,9876543210\n" +
            "Bad Email,not-an-email,9876543210\n" +
            $"Dup Seed,{zoneAdmin.Email},9876543210\n";

        using var previewReq = CreateCsvUploadRequest("/api/imports/customers/preview", zoneToken, "customers.csv", mixedCsv);
        var previewResp = await fixture.Client.SendAsync(previewReq);
        Assert.Equal(HttpStatusCode.OK, previewResp.StatusCode);
        var preview = await previewResp.Content.ReadFromJsonAsync<CustomerImportPreviewResponse>(JsonOptions);
        Assert.NotNull(preview);
        Assert.Equal(3, preview!.TotalRows);
        Assert.Equal(1, preview.ValidCount);
        Assert.Equal(2, preview.ErrorCount);
        Assert.False(preview.CanConfirm);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var userCountAfter = await scope.ServiceProvider.GetRequiredService<MdmsDbContext>().Users.CountAsync();
            Assert.Equal(userCountBefore, userCountAfter);
        }
    }

    [Fact]
    public async Task M11_CustomerConfirm_IsTransactional_HandlesStaleDuplicate_AndDefersEmailsUntilCommit()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var zoneToken = await LoginAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        var suffix = Guid.NewGuid().ToString("N")[..8];
        var email1 = $"bulk.cust1.{suffix}@example.com";
        var email2 = $"bulk.cust2.{suffix}@example.com";

        var csv = $"FullName,Email,Phone\nBulk Cust One,{email1},9111111111\nBulk Cust Two,{email2},9222222222\n";
        using var previewReq = CreateCsvUploadRequest("/api/imports/customers/preview", zoneToken, "customers.csv", csv);
        var preview = await (await fixture.Client.SendAsync(previewReq))
            .Content.ReadFromJsonAsync<CustomerImportPreviewResponse>(JsonOptions);
        Assert.True(preview!.CanConfirm);

        // Simulate stale preview: create email2 via normal API before confirm
        using var createConflictReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/users", zoneToken);
        createConflictReq.Content = JsonContent.Create(new CreateUserRequest("Existing Two", email2, null, MdmsRoles.Consumer, zoneAdmin.ZoneId));
        Assert.Equal(HttpStatusCode.Created, (await fixture.Client.SendAsync(createConflictReq)).StatusCode);

        var emailsSentBefore = fixture.EmailService.SentEmails.Count;

        // Confirm stale preview: must reject all-or-nothing (409), not create email1, and send ZERO setup emails!
        using var staleConfirmReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/imports/customers/confirm", zoneToken);
        staleConfirmReq.Content = JsonContent.Create(new ConfirmCustomerImportRequest(
            preview.Rows.Select(r => new CustomerImportRowInput(r.RowNumber, r.FullName, r.Email, r.Phone)).ToList(),
            "react"));
        var staleResp = await fixture.Client.SendAsync(staleConfirmReq);
        Assert.Equal(HttpStatusCode.Conflict, staleResp.StatusCode);
        Assert.Equal(emailsSentBefore, fixture.EmailService.SentEmails.Count);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.False(await db.Users.AnyAsync(u => u.Email == email1));
        }

        // Now confirm a clean batch -> commits both and sends 2 setup emails
        var cleanEmail1 = $"clean.cust1.{suffix}@example.com";
        var cleanEmail2 = $"clean.cust2.{suffix}@example.com";
        using var cleanConfirmReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/imports/customers/confirm", zoneToken);
        cleanConfirmReq.Content = JsonContent.Create(new ConfirmCustomerImportRequest(
            [
                new CustomerImportRowInput(2, "Clean Cust One", cleanEmail1, "9333333333"),
                new CustomerImportRowInput(3, "Clean Cust Two", cleanEmail2, "9444444444")
            ],
            "react"));
        var cleanResp = await fixture.Client.SendAsync(cleanConfirmReq);
        Assert.Equal(HttpStatusCode.OK, cleanResp.StatusCode);
        var confirmed = await cleanResp.Content.ReadFromJsonAsync<ConfirmCustomerImportResponse>(JsonOptions);
        Assert.Equal(2, confirmed!.ImportedCount);
        Assert.Equal(0, confirmed.EmailFailureCount);
        Assert.Equal(emailsSentBefore + 2, fixture.EmailService.SentEmails.Count);
    }

    [Fact]
    public async Task M11_MeterPreviewAndConfirm_ValidatesOwnerZone_AndCommitsTransactionally()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var ownZoneId = zoneAdmin.ZoneId!.Value;
        var otherZoneId = await GetDifferentZoneIdAsync(ownZoneId);
        var ownConsumer = await GetSeededConsumerInZoneAsync(ownZoneId);
        var otherConsumer = await GetSeededConsumerInZoneAsync(otherZoneId);

        var zoneToken = await LoginAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        var m1 = $"MTR-M11-{suffix}-1";
        var m2 = $"MTR-M11-{suffix}-2";

        // Preview with one valid row and one cross-zone owner row -> error, zero DB writes
        var badCsv =
            "MeterNumber,OwnerEmail,Address,InstalledDate,TariffCategory,Status,LastReading\n" +
            $"{m1},{ownConsumer.Email},\"123 Main St, Mangalore\",2026-01-15,Domestic,Active,120.5\n" +
            $"{m2},{otherConsumer.Email},456 Cross St,2026-01-15,Domestic,Active,50\n";

        using var badPreviewReq = CreateCsvUploadRequest("/api/imports/meters/preview", zoneToken, "meters.csv", badCsv);
        var badPreview = await (await fixture.Client.SendAsync(badPreviewReq))
            .Content.ReadFromJsonAsync<MeterImportPreviewResponse>(JsonOptions);
        Assert.Equal(1, badPreview!.ValidCount);
        Assert.Equal(1, badPreview.ErrorCount);
        Assert.False(badPreview.CanConfirm);

        // Clean preview + confirm
        var goodCsv =
            "MeterNumber,OwnerEmail,Address,InstalledDate,TariffCategory,Status,LastReading\n" +
            $"{m1},{ownConsumer.Email},\"123 Main St, Mangalore\",2026-01-15,Domestic,Active,120.5\n" +
            $"{m2},{ownConsumer.Email},456 Second St,2026-02-01,Commercial,Active,250\n";

        using var goodPreviewReq = CreateCsvUploadRequest("/api/imports/meters/preview", zoneToken, "meters.csv", goodCsv);
        var goodPreview = await (await fixture.Client.SendAsync(goodPreviewReq))
            .Content.ReadFromJsonAsync<MeterImportPreviewResponse>(JsonOptions);
        Assert.True(goodPreview!.CanConfirm);

        using var confirmReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/imports/meters/confirm", zoneToken);
        confirmReq.Content = JsonContent.Create(new ConfirmMeterImportRequest(
            goodPreview.Rows.Select(r => new MeterImportRowInput(
                r.RowNumber, r.MeterNumber, r.OwnerEmail, r.Address, r.InstalledDate, r.TariffCategory, r.Status, r.LastReading)).ToList()));
        var confirmResp = await fixture.Client.SendAsync(confirmReq);
        Assert.Equal(HttpStatusCode.OK, confirmResp.StatusCode);
        var confirmed = await confirmResp.Content.ReadFromJsonAsync<ConfirmMeterImportResponse>(JsonOptions);
        Assert.Equal(2, confirmed!.ImportedCount);

        // Stale confirm (same meters again) rejected 409
        using var staleConfirmReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/imports/meters/confirm", zoneToken);
        staleConfirmReq.Content = JsonContent.Create(new ConfirmMeterImportRequest(
            goodPreview.Rows.Select(r => new MeterImportRowInput(
                r.RowNumber, r.MeterNumber, r.OwnerEmail, r.Address, r.InstalledDate, r.TariffCategory, r.Status, r.LastReading)).ToList()));
        Assert.Equal(HttpStatusCode.Conflict, (await fixture.Client.SendAsync(staleConfirmReq)).StatusCode);
    }

    [Fact]
    public async Task M11_MeterExport_ExportsAllFilteredRows_ProtectsFormulaInjection_And_BulkDeactivate_ReturnsOutcomes()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var ownZoneId = zoneAdmin.ZoneId!.Value;
        var otherZoneId = await GetDifferentZoneIdAsync(ownZoneId);
        var ownConsumer = await GetSeededConsumerInZoneAsync(ownZoneId);
        var otherConsumer = await GetSeededConsumerInZoneAsync(otherZoneId);

        int formulaMeterId, normalMeterId, foreignMeterId;
        var suffix = Guid.NewGuid().ToString("N")[..6].ToUpperInvariant();
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var fm = new Meter
            {
                MeterNumber = $"MTR-EXP-{suffix}-1",
                OwnerUserId = ownConsumer.Id,
                ZoneId = ownZoneId,
                Address = "=CMD()|\"quote\",comma",
                Status = "Active",
                LastReading = 10m
            };
            var nm = new Meter
            {
                MeterNumber = $"MTR-EXP-{suffix}-2",
                OwnerUserId = ownConsumer.Id,
                ZoneId = ownZoneId,
                Address = "+SUM(A1:A2)",
                Status = "Active",
                LastReading = 20m
            };
            var foreign = new Meter
            {
                MeterNumber = $"MTR-FOREIGN-{suffix}",
                OwnerUserId = otherConsumer.Id,
                ZoneId = otherZoneId,
                Address = "Other Zone",
                Status = "Active",
                LastReading = 30m
            };
            db.Meters.AddRange(fm, nm, foreign);
            await db.SaveChangesAsync();
            formulaMeterId = fm.MeterId;
            normalMeterId = nm.MeterId;
            foreignMeterId = foreign.MeterId;
        }

        var zoneToken = await LoginAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        // Export filtered by search=MTR-EXP-{suffix} with pageSize=1 -> must still export ALL 2 matching rows!
        using var exportReq = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"/api/meters/export?search=MTR-EXP-{suffix}&pageSize=1&sortBy=meterNumber&sortDir=asc",
            zoneToken);
        var exportResp = await fixture.Client.SendAsync(exportReq);
        Assert.Equal(HttpStatusCode.OK, exportResp.StatusCode);
        Assert.Equal("text/csv", exportResp.Content.Headers.ContentType?.MediaType);

        var csvContent = await exportResp.Content.ReadAsStringAsync();
        Assert.Contains($"MTR-EXP-{suffix}-1", csvContent);
        Assert.Contains($"MTR-EXP-{suffix}-2", csvContent);
        // Formula injection neutralized with leading single quote inside CSV quotes
        Assert.Contains("\"'=CMD()|\"\"quote\"\",comma\"", csvContent);
        Assert.Contains("'+SUM(A1:A2)", csvContent);
        // Foreign zone meter never included
        Assert.DoesNotContain($"MTR-FOREIGN-{suffix}", csvContent);

        // Bulk deactivate: own meter + foreign meter + non-existent meter
        using var bulkReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/meters/bulk-deactivate", zoneToken);
        bulkReq.Content = JsonContent.Create(new BulkDeactivateMetersRequest(
            [formulaMeterId, foreignMeterId, 99999999],
            "End of contract"));
        var bulkResp = await fixture.Client.SendAsync(bulkReq);
        Assert.Equal(HttpStatusCode.OK, bulkResp.StatusCode);

        var bulkResult = await bulkResp.Content.ReadFromJsonAsync<BulkMeterDeactivationResponse>(JsonOptions);
        Assert.NotNull(bulkResult);
        Assert.Equal(3, bulkResult!.RequestedCount);
        Assert.Equal(1, bulkResult.SucceededCount);
        Assert.Equal(0, bulkResult.SkippedCount);
        Assert.Equal(2, bulkResult.FailedCount);
        Assert.Contains(bulkResult.Outcomes, o => o.MeterId == formulaMeterId && o.Outcome == "Deactivated");
        Assert.Contains(bulkResult.Outcomes, o => o.MeterId == foreignMeterId && o.Outcome == "Forbidden");
        Assert.Contains(bulkResult.Outcomes, o => o.MeterId == 99999999 && o.Outcome == "NotFound");

        // Verify foreign meter and unselected normalMeterId remained Active
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.Equal("Deactivated", (await db.Meters.AsNoTracking().FirstAsync(m => m.MeterId == formulaMeterId)).Status);
            Assert.Equal("Active", (await db.Meters.AsNoTracking().FirstAsync(m => m.MeterId == normalMeterId)).Status);
            Assert.Equal("Active", (await db.Meters.AsNoTracking().FirstAsync(m => m.MeterId == foreignMeterId)).Status);
        }

        // Individual deactivation still works on normalMeterId
        using var singleDeactReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/meters/{normalMeterId}/status", zoneToken);
        singleDeactReq.Content = JsonContent.Create(new UpdateMeterStatusRequest("Deactivated", "Single test"));
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(singleDeactReq)).StatusCode);
    }

    private async Task<User> GetSeededUserByRoleAsync(string roleName, int skip = 0)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var roleId = await db.Roles.Where(r => r.Name == roleName).Select(r => r.Id).FirstAsync();
        var userIds = db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId);
        return await db.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.Status == "Active")
            .OrderBy(u => u.Id)
            .Skip(skip)
            .FirstAsync();
    }

    private async Task<User> GetSeededConsumerInZoneAsync(int zoneId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var roleId = await db.Roles.Where(r => r.Name == MdmsRoles.Consumer).Select(r => r.Id).FirstAsync();
        var userIds = db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId);
        return await db.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.Status == "Active" && u.ZoneId == zoneId)
            .OrderBy(u => u.Id)
            .FirstAsync();
    }

    private async Task<int> GetDifferentZoneIdAsync(int excludeZoneId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        return await db.Zones.AsNoTracking().Where(z => z.ZoneId != excludeZoneId).Select(z => z.ZoneId).FirstAsync();
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var resp = await fixture.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var payload = await resp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        return payload!.AccessToken;
    }

    private static HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static HttpRequestMessage CreateCsvUploadRequest(string url, string token, string fileName, string csvContent)
    {
        var form = new MultipartFormDataContent();
        var fileContent = new ByteArrayContent(Encoding.UTF8.GetBytes(csvContent));
        fileContent.Headers.ContentType = new MediaTypeHeaderValue("text/csv");
        form.Add(fileContent, "file", fileName);

        var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
