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

public sealed class CapturingEmailService : IEmailService
{
    public sealed record SentEmail(string Kind, string RecipientEmail, string RecipientName, string Url);

    private readonly object _lock = new();
    public List<SentEmail> SentEmails { get; } = [];
    public bool SimulateFailure { get; set; }

    public Task<EmailSendResult> SendAccountSetupEmailAsync(
        string recipientEmail,
        string recipientName,
        string setupUrl,
        CancellationToken cancellationToken = default)
    {
        if (SimulateFailure)
        {
            return Task.FromResult(new EmailSendResult(false, EmailDeliveryStatuses.Failed, "Simulated SMTP outage."));
        }

        lock (_lock)
        {
            SentEmails.Add(new SentEmail("AccountSetup", recipientEmail, recipientName, setupUrl));
        }

        return Task.FromResult(new EmailSendResult(true, EmailDeliveryStatuses.Sent));
    }

    public Task<EmailSendResult> SendPasswordResetEmailAsync(
        string recipientEmail,
        string recipientName,
        string resetUrl,
        CancellationToken cancellationToken = default)
    {
        if (SimulateFailure)
        {
            return Task.FromResult(new EmailSendResult(false, EmailDeliveryStatuses.Failed, "Simulated SMTP outage."));
        }

        lock (_lock)
        {
            SentEmails.Add(new SentEmail("PasswordReset", recipientEmail, recipientName, resetUrl));
        }

        return Task.FromResult(new EmailSendResult(true, EmailDeliveryStatuses.Sent));
    }

    public string? GetLatestTokenFor(string recipientEmail, string kind)
    {
        lock (_lock)
        {
            var entry = SentEmails.LastOrDefault(e =>
                string.Equals(e.RecipientEmail, recipientEmail, StringComparison.OrdinalIgnoreCase) &&
                string.Equals(e.Kind, kind, StringComparison.OrdinalIgnoreCase));
            if (entry is null) return null;

            var uri = new Uri(entry.Url);
            var segment = uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).LastOrDefault();
            return segment is null ? null : Uri.UnescapeDataString(segment);
        }
    }
}

public sealed class M07M08M09WebAppFixture : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m07_09_test_{Guid.NewGuid():N}";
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

public class M07M08M09ManagementIntegrationTests(M07M08M09WebAppFixture fixture)
    : IClassFixture<M07M08M09WebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task M08_Provisioning_Setup_Login_And_ResetPassword_AreSingleUse_AndReplayProtected()
    {
        var enterpriseToken = await LoginAsRoleAsync(MdmsRoles.EnterpriseAdmin);

        // 1. Enterprise creates a new Zone with inline ZoneAdmin provisioning
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var adminEmail = $"zoneadmin.{uniqueSuffix}@mdms.local";
        var createZoneReq = new CreateZoneRequest(
            ZoneName: $"Test Zone {uniqueSuffix}",
            Location: "North Sector",
            Pincode: "560001",
            Description: "Integration test zone",
            Latitude: 12.9716m,
            Longitude: 77.5946m,
            NewAdmin: new CreateZoneAdminInlineRequest(
                FullName: "Test Zone Admin",
                Email: adminEmail,
                Phone: "9876543210",
                ClientApp: "react"));

        var zoneResp = await SendJsonAsync(HttpMethod.Post, "/api/zones", createZoneReq, enterpriseToken);
        Assert.Equal(HttpStatusCode.Created, zoneResp.StatusCode);

        var createdZone = await zoneResp.Content.ReadFromJsonAsync<ZoneMutationResponse>(JsonOptions);
        Assert.NotNull(createdZone);
        Assert.Equal(EmailDeliveryStatuses.Sent, createdZone!.AdminEmailDeliveryStatus);
        Assert.NotNull(createdZone.Zone.AdminUserId);

        var setupToken = fixture.EmailService.GetLatestTokenFor(adminEmail, "AccountSetup");
        Assert.False(string.IsNullOrWhiteSpace(setupToken));

        // 2. Setup password activates Pending account
        var newPass = "ZoneAdminPass@2026!";
        var setupResp = await fixture.Client.PostAsJsonAsync("/api/auth/setup-password", new ResetPasswordRequest(setupToken!, newPass));
        Assert.Equal(HttpStatusCode.OK, setupResp.StatusCode);

        // 3. Replaying the same setup token fails
        var replaySetupResp = await fixture.Client.PostAsJsonAsync("/api/auth/setup-password", new ResetPasswordRequest(setupToken!, newPass));
        Assert.Equal(HttpStatusCode.BadRequest, replaySetupResp.StatusCode);

        // 4. Provisioned ZoneAdmin can log in
        var zoneAdminToken = await LoginAsync(adminEmail, newPass);
        Assert.False(string.IsNullOrWhiteSpace(zoneAdminToken));

        // 5. Forgot password returns generic 200 for unknown and known emails
        var unknownForgotResp = await fixture.Client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest($"unknown.{uniqueSuffix}@mdms.local", "razor"));
        Assert.Equal(HttpStatusCode.OK, unknownForgotResp.StatusCode);

        var knownForgotResp = await fixture.Client.PostAsJsonAsync("/api/auth/forgot-password", new ForgotPasswordRequest(adminEmail, "razor"));
        Assert.Equal(HttpStatusCode.OK, knownForgotResp.StatusCode);

        var resetToken = fixture.EmailService.GetLatestTokenFor(adminEmail, "PasswordReset");
        Assert.False(string.IsNullOrWhiteSpace(resetToken));

        // 6. Reset password works once and rejects replay
        var resetPass = "ZoneAdminReset@2026!";
        var resetResp = await fixture.Client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(resetToken!, resetPass));
        Assert.Equal(HttpStatusCode.OK, resetResp.StatusCode);

        var replayResetResp = await fixture.Client.PostAsJsonAsync("/api/auth/reset-password", new ResetPasswordRequest(resetToken!, resetPass));
        Assert.Equal(HttpStatusCode.BadRequest, replayResetResp.StatusCode);

        // 7. New password works for login
        var postResetToken = await LoginAsync(adminEmail, resetPass);
        Assert.False(string.IsNullOrWhiteSpace(postResetToken));
    }

    [Fact]
    public async Task M08_SmtpFailure_AllowsSafeRetry_WithoutDuplicateAccount()
    {
        var (zoneAdminToken, _) = await LoginAsZoneAdminAsync();
        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var customerEmail = $"retry.customer.{uniqueSuffix}@mdms.local";

        fixture.EmailService.SimulateFailure = true;
        try
        {
            var createResp = await SendJsonAsync(
                HttpMethod.Post,
                "/api/users",
                new CreateUserRequest("Retry Customer", customerEmail, "9123456789", MdmsRoles.Consumer),
                zoneAdminToken);

            Assert.Equal(HttpStatusCode.Created, createResp.StatusCode);
            var created = await createResp.Content.ReadFromJsonAsync<UserMutationResponse>(JsonOptions);
            Assert.NotNull(created);
            Assert.Equal(EmailDeliveryStatuses.Failed, created!.EmailDeliveryStatus);
            Assert.Equal("Pending", created.User.Status);

            fixture.EmailService.SimulateFailure = false;
            var resendResp = await SendJsonAsync(
                HttpMethod.Post,
                $"/api/users/{created.User.UserId}/resend-setup",
                new ResendSetupRequest("react"),
                zoneAdminToken);

            Assert.Equal(HttpStatusCode.OK, resendResp.StatusCode);
            var resent = await resendResp.Content.ReadFromJsonAsync<UserMutationResponse>(JsonOptions);
            Assert.NotNull(resent);
            Assert.Equal(EmailDeliveryStatuses.Sent, resent!.EmailDeliveryStatus);
        }
        finally
        {
            fixture.EmailService.SimulateFailure = false;
        }
    }

    [Fact]
    public async Task M09_EnterpriseCannotCreateCustomer_AndZoneAdminCannotCrossZoneOrEscalate()
    {
        var enterpriseToken = await LoginAsRoleAsync(MdmsRoles.EnterpriseAdmin);
        var (zoneAdminToken, ownZoneId) = await LoginAsZoneAdminAsync();
        var otherZoneId = await GetDifferentZoneIdAsync(ownZoneId);

        // Enterprise cannot create Consumer
        var entCustomerResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/users",
            new CreateUserRequest("Blocked Customer", $"blocked.{Guid.NewGuid():N}@mdms.local", null, MdmsRoles.Consumer, ownZoneId),
            enterpriseToken);
        Assert.Equal(HttpStatusCode.Forbidden, entCustomerResp.StatusCode);

        // ZoneAdmin cannot create ZoneAdmin
        var zaAdminResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/users",
            new CreateUserRequest("Blocked Admin", $"blockedza.{Guid.NewGuid():N}@mdms.local", null, MdmsRoles.ZoneAdmin, ownZoneId),
            zoneAdminToken);
        Assert.Equal(HttpStatusCode.Forbidden, zaAdminResp.StatusCode);

        // ZoneAdmin cannot create customer in another zone
        var crossZoneResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/users",
            new CreateUserRequest("Cross Zone", $"cross.{Guid.NewGuid():N}@mdms.local", null, MdmsRoles.Consumer, otherZoneId),
            zoneAdminToken);
        Assert.Equal(HttpStatusCode.Forbidden, crossZoneResp.StatusCode);

        // Enterprise cannot create new meters (ZoneAdmin only)
        var entMeterResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/meters",
            new CreateMeterRequest($"MTR-ENT-{Guid.NewGuid():N}"[..16], 4, ownZoneId),
            enterpriseToken);
        Assert.Equal(HttpStatusCode.Forbidden, entMeterResp.StatusCode);
    }

    [Fact]
    public async Task M09_ZoneCustomerMeterLifecycle_Duplicates_AuditLogs_And_DeactivationCascade()
    {
        var enterpriseToken = await LoginAsRoleAsync(MdmsRoles.EnterpriseAdmin);
        var (zoneAdminToken, ownZoneId) = await LoginAsZoneAdminAsync();

        var uniqueSuffix = Guid.NewGuid().ToString("N")[..8];
        var customerEmail = $"cust.{uniqueSuffix}@mdms.local";

        // 1. ZoneAdmin creates customer in own zone
        var createCustResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/users",
            new CreateUserRequest("Lifecycle Customer", customerEmail, "9000011111", MdmsRoles.Consumer),
            zoneAdminToken);
        Assert.Equal(HttpStatusCode.Created, createCustResp.StatusCode);
        var createdCust = await createCustResp.Content.ReadFromJsonAsync<UserMutationResponse>(JsonOptions);
        var customerId = createdCust!.User.UserId;

        // 2. Duplicate email returns 409 Conflict
        var dupEmailResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/users",
            new CreateUserRequest("Dup Customer", customerEmail, null, MdmsRoles.Consumer),
            zoneAdminToken);
        Assert.Equal(HttpStatusCode.Conflict, dupEmailResp.StatusCode);

        // 3. ZoneAdmin creates meter for customer
        var meterNum = $"MTR-{uniqueSuffix}".ToUpperInvariant();
        var createMeterResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/meters",
            new CreateMeterRequest(meterNum, customerId, null, "123 Main St", new DateOnly(2026, 12, 1), "Residential", "Active", 10m),
            zoneAdminToken);
        Assert.Equal(HttpStatusCode.Created, createMeterResp.StatusCode);
        var createdMeter = await createMeterResp.Content.ReadFromJsonAsync<MeterDto>(JsonOptions);
        Assert.NotNull(createdMeter);

        // 4. Duplicate meter number returns 409 Conflict
        var dupMeterResp = await SendJsonAsync(
            HttpMethod.Post,
            "/api/meters",
            new CreateMeterRequest(meterNum, customerId),
            zoneAdminToken);
        Assert.Equal(HttpStatusCode.Conflict, dupMeterResp.StatusCode);

        // 5. Deactivate customer cascades to their active meter
        var deactivateCustResp = await SendJsonAsync(
            HttpMethod.Patch,
            $"/api/users/{customerId}/status",
            new UpdateUserStatusRequest("Deactivated", "Moved out"),
            zoneAdminToken);
        Assert.Equal(HttpStatusCode.OK, deactivateCustResp.StatusCode);
        var deactivatedCust = await deactivateCustResp.Content.ReadFromJsonAsync<UserMutationResponse>(JsonOptions);
        Assert.Equal("Deactivated", deactivatedCust!.User.Status);
        Assert.Equal(1, deactivatedCust.AffectedMeterCount);

        // 6. Enterprise checks zone deactivation impact and audit logs
        var impactResp = await SendGetAsync($"/api/zones/{ownZoneId}/deactivation-impact", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, impactResp.StatusCode);

        var auditResp = await SendGetAsync("/api/auditlogs/paged?action=User.Deactivate", enterpriseToken);
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);
        var auditPage = await auditResp.Content.ReadFromJsonAsync<PagedResult<AuditLogListItemDto>>(JsonOptions);
        Assert.NotNull(auditPage);
        Assert.Contains(auditPage!.Items, a => a.Action == "User.Deactivate" && a.Resource == $"User:{customerId}");

        // 7. ZoneAdmin cannot access audit logs
        var zaAuditResp = await SendGetAsync("/api/auditlogs/paged", zoneAdminToken);
        Assert.Equal(HttpStatusCode.Forbidden, zaAuditResp.StatusCode);
    }

    private async Task<string> LoginAsRoleAsync(string roleName)
    {
        var user = await GetSeededUserByRoleAsync(roleName);
        return await LoginAsync(user.Email!, M03AuthWebAppFixture.SeedPassword);
    }

    private async Task<(string Token, int ZoneId)> LoginAsZoneAdminAsync()
    {
        var user = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var token = await LoginAsync(user.Email!, M03AuthWebAppFixture.SeedPassword);
        return (token, user.ZoneId!.Value);
    }

    private async Task<User> GetSeededUserByRoleAsync(string roleName)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var roleId = await db.Roles.Where(r => r.Name == roleName).Select(r => r.Id).FirstAsync();
        var userIds = db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId);
        return await db.Users.FirstAsync(u => userIds.Contains(u.Id) && u.Status == "Active");
    }

    private async Task<int> GetDifferentZoneIdAsync(int excludeZoneId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        return await db.Zones.Where(z => z.ZoneId != excludeZoneId).Select(z => z.ZoneId).FirstAsync();
    }

    private async Task<string> LoginAsync(string email, string password)
    {
        var resp = await fixture.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        resp.EnsureSuccessStatusCode();
        var body = await resp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        return body!.AccessToken;
    }

    private async Task<HttpResponseMessage> SendGetAsync(string url, string token)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await fixture.Client.SendAsync(req);
    }

    private async Task<HttpResponseMessage> SendJsonAsync<T>(HttpMethod method, string url, T payload, string token)
    {
        using var req = new HttpRequestMessage(method, url)
        {
            Content = JsonContent.Create(payload)
        };
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await fixture.Client.SendAsync(req);
    }
}
