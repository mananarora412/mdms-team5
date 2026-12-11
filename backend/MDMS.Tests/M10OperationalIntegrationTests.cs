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
using Microsoft.Extensions.Logging;
using Npgsql;

namespace MDMS.Tests;

public sealed class M10WebAppFixture : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m10_test_{Guid.NewGuid():N}";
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

public class M10OperationalIntegrationTests(M10WebAppFixture fixture)
    : IClassFixture<M10WebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task M10_Profile_Update_SynchronizesEmail_RejectsDuplicate_And_PasswordChange_InvalidatesOldTokens()
    {
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer, skip: 0);
        var otherUser = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin, skip: 0);
        var oldToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        // Duplicate email check against existing user
        using var dupReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/profile", oldToken);
        dupReq.Content = JsonContent.Create(new UpdateProfileRequest(consumer.FullName, otherUser.Email!, "9999999999"));
        var dupResp = await fixture.Client.SendAsync(dupReq);
        Assert.Equal(HttpStatusCode.Conflict, dupResp.StatusCode);

        // Valid self-profile update (also try sending extra role/zoneId/status fields in JSON to ensure ignored)
        const string updatedEmail = "consumer.updated.m10@example.com";
        using var updateReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/profile", oldToken);
        updateReq.Content = new StringContent(
            $$"""{"fullName":"Consumer M10 Updated","email":"{{updatedEmail}}","phone":"9876543211","role":"EnterpriseAdmin","zoneId":99,"status":"Deactivated"}""",
            System.Text.Encoding.UTF8,
            "application/json");
        var updateResp = await fixture.Client.SendAsync(updateReq);
        Assert.Equal(HttpStatusCode.OK, updateResp.StatusCode);

        var updatedProfile = await updateResp.Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);
        Assert.NotNull(updatedProfile);
        Assert.Equal("Consumer M10 Updated", updatedProfile!.FullName);
        Assert.Equal(updatedEmail, updatedProfile.Email);
        Assert.Equal("9876543211", updatedProfile.Phone);
        Assert.Equal(MdmsRoles.Consumer, updatedProfile.Role);
        Assert.Equal(consumer.ZoneId, updatedProfile.ZoneId);
        Assert.Equal("Active", updatedProfile.Status);

        // Verify Identity Email & UserName synchronized in DB
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var dbUser = await db.Users.AsNoTracking().FirstAsync(u => u.Id == consumer.Id);
            Assert.Equal(updatedEmail, dbUser.Email);
            Assert.Equal(updatedEmail.ToUpperInvariant(), dbUser.NormalizedEmail);
            Assert.Equal(updatedEmail, dbUser.UserName);
        }

        // Wrong current password rejected
        using var badPwReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/profile/change-password", oldToken);
        badPwReq.Content = JsonContent.Create(new ChangePasswordRequest("WrongPass1", "NewStrong123", "NewStrong123"));
        var badPwResp = await fixture.Client.SendAsync(badPwReq);
        Assert.Equal(HttpStatusCode.BadRequest, badPwResp.StatusCode);

        // Weak new password rejected
        using var weakPwReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/profile/change-password", oldToken);
        weakPwReq.Content = JsonContent.Create(new ChangePasswordRequest(M03AuthWebAppFixture.SeedPassword, "weak", "weak"));
        var weakPwResp = await fixture.Client.SendAsync(weakPwReq);
        Assert.Equal(HttpStatusCode.BadRequest, weakPwResp.StatusCode);

        // Valid password change
        const string newPassword = "AnanyaNewPassword#2026";
        using var changePwReq = CreateAuthorizedRequest(HttpMethod.Post, "/api/profile/change-password", oldToken);
        changePwReq.Content = JsonContent.Create(new ChangePasswordRequest(M03AuthWebAppFixture.SeedPassword, newPassword, newPassword));
        var changePwResp = await fixture.Client.SendAsync(changePwReq);
        Assert.Equal(HttpStatusCode.OK, changePwResp.StatusCode);

        var changePayload = await changePwResp.Content.ReadFromJsonAsync<ChangePasswordResponse>(JsonOptions);
        Assert.NotNull(changePayload);
        Assert.False(string.IsNullOrWhiteSpace(changePayload!.AccessToken));

        // Old token must now be invalidated (401)
        using var oldMeReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/me", oldToken);
        var oldMeResp = await fixture.Client.SendAsync(oldMeReq);
        Assert.Equal(HttpStatusCode.Unauthorized, oldMeResp.StatusCode);

        // New token works
        using var newMeReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/profile", changePayload.AccessToken);
        var newMeResp = await fixture.Client.SendAsync(newMeReq);
        Assert.Equal(HttpStatusCode.OK, newMeResp.StatusCode);

        // Login with new email & new password works
        var freshToken = await LoginAndGetTokenAsync(updatedEmail, newPassword);
        Assert.False(string.IsNullOrWhiteSpace(freshToken));
    }

    [Fact]
    public async Task M10_Settings_ZoneAndEnterprise_Persist_AndEnforceAuthorization()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin, skip: 0);
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin, skip: 0);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer, skip: 1);
        var ownZoneId = zoneAdmin.ZoneId!.Value;
        var otherZoneId = await GetDifferentZoneIdAsync(ownZoneId);

        var zone1Token = await LoginAndGetTokenAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var enterpriseToken = await LoginAndGetTokenAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        // Consumer cannot update zone or enterprise settings
        using var consumerZoneReq = CreateAuthorizedRequest(HttpMethod.Put, $"/api/zonesettings/zone/{ownZoneId}", consumerToken);
        consumerZoneReq.Content = JsonContent.Create(new UpdateZoneSettingRequest(HighConsumptionThreshold: 500m));
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(consumerZoneReq)).StatusCode);

        // ZoneAdmin cannot update another zone's settings
        using var crossZoneReq = CreateAuthorizedRequest(HttpMethod.Put, $"/api/zonesettings/zone/{otherZoneId}", zone1Token);
        crossZoneReq.Content = JsonContent.Create(new UpdateZoneSettingRequest(HighConsumptionThreshold: 500m));
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(crossZoneReq)).StatusCode);

        // Invalid threshold (Low >= High) rejected
        using var invalidThresholdReq = CreateAuthorizedRequest(HttpMethod.Put, $"/api/zonesettings/zone/{ownZoneId}", zone1Token);
        invalidThresholdReq.Content = JsonContent.Create(new UpdateZoneSettingRequest(
            HighConsumptionThreshold: 100m,
            LowConsumptionThreshold: 150m));
        Assert.Equal(HttpStatusCode.BadRequest, (await fixture.Client.SendAsync(invalidThresholdReq)).StatusCode);

        // ZoneAdmin updates own zone settings
        using var validZoneReq = CreateAuthorizedRequest(HttpMethod.Put, $"/api/zonesettings/zone/{ownZoneId}", zone1Token);
        validZoneReq.Content = JsonContent.Create(new UpdateZoneSettingRequest(
            HighConsumptionThreshold: 950m,
            LowConsumptionThreshold: 25m,
            AbnormalReadingFrequency: 4,
            InactiveMeterDuration: 14,
            EmailNotifications: true,
            SmsNotifications: true));
        var zoneResp = await fixture.Client.SendAsync(validZoneReq);
        Assert.Equal(HttpStatusCode.OK, zoneResp.StatusCode);
        var updatedZoneSetting = await zoneResp.Content.ReadFromJsonAsync<ZoneSettingDto>(JsonOptions);
        Assert.Equal(950m, updatedZoneSetting!.HighConsumptionThreshold);
        Assert.Equal(25m, updatedZoneSetting.LowConsumptionThreshold);
        Assert.True(updatedZoneSetting.Smsnotifications);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var zoneAudit = await db.AuditLogs.AsNoTracking()
                .Where(a => a.UserId == zoneAdmin.Id && a.Action == "ZoneSetting.Update" && a.Resource == $"ZoneSetting:{ownZoneId}")
                .OrderByDescending(a => a.Timestamp)
                .FirstAsync();
            Assert.Equal("Success", zoneAudit.Status);
            Assert.Equal(DateTimeKind.Utc, zoneAudit.Timestamp!.Value.Kind);
            Assert.Contains("HighConsumptionThreshold=", zoneAudit.Details);
            Assert.Contains("->950", zoneAudit.Details);
        }

        // Zone Admin cannot update Enterprise settings
        using var zoneEntReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings", zone1Token);
        zoneEntReq.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(AutoLogoutTimer: 45));
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(zoneEntReq)).StatusCode);

        // Enterprise Admin updates Enterprise settings
        using var entReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings", enterpriseToken);
        entReq.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(
            DataRetentionPeriod: 365,
            AutoLogoutTimer: 45,
            AuditLogRetention: 180,
            TimeZone: "Asia/Kolkata",
            DefaultLanguage: "en-IN",
            Currency: "INR",
            EmailNotifications: true,
            SmsNotifications: false));
        var entResp = await fixture.Client.SendAsync(entReq);
        Assert.Equal(HttpStatusCode.OK, entResp.StatusCode);
        var updatedEnt = await entResp.Content.ReadFromJsonAsync<EnterpriseSettingDto>(JsonOptions);
        Assert.Equal(365, updatedEnt!.DataRetentionPeriod);
        Assert.Equal(45, updatedEnt.AutoLogoutTimer);
        Assert.Equal("Asia/Kolkata", updatedEnt.TimeZone);
        Assert.Equal("INR", updatedEnt.Currency);

        // Verify reload via GET /api/enterprisesettings/current
        using var getEntReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/current", enterpriseToken);
        var getEntResp = await fixture.Client.SendAsync(getEntReq);
        Assert.Equal(HttpStatusCode.OK, getEntResp.StatusCode);
        var reloadedEnt = await getEntResp.Content.ReadFromJsonAsync<EnterpriseSettingDto>(JsonOptions);
        Assert.Equal(45, reloadedEnt!.AutoLogoutTimer);
    }

    [Fact]
    public async Task M10_Notifications_Isolation_UnreadCount_MarkRead_AndPreferences()
    {
        var userA = await GetSeededUserByRoleAsync(MdmsRoles.Consumer, skip: 1);
        var userB = await GetSeededUserByRoleAsync(MdmsRoles.Consumer, skip: 2);

        // Seed deterministic unread notifications for userA and userB
        int userANotif1, userANotif2, userBNotif1;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var n1 = new Notification { UserId = userA.Id, Title = "UserA Alert 1", Message = "Msg 1", Type = "Alert", IsRead = false };
            var n2 = new Notification { UserId = userA.Id, Title = "UserA Alert 2", Message = "Msg 2", Type = "Bill", IsRead = false };
            var n3 = new Notification { UserId = userB.Id, Title = "UserB Alert 1", Message = "Msg 3", Type = "Alert", IsRead = false };
            db.Notifications.AddRange(n1, n2, n3);
            await db.SaveChangesAsync();
            userANotif1 = n1.NotificationId;
            userANotif2 = n2.NotificationId;
            userBNotif1 = n3.NotificationId;
        }

        var tokenA = await LoginAndGetTokenAsync(userA.Email!, M03AuthWebAppFixture.SeedPassword);
        var tokenB = await LoginAndGetTokenAsync(userB.Email!, M03AuthWebAppFixture.SeedPassword);

        // userA unread count before
        using var countBeforeReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/notifications/unread-count", tokenA);
        var countBefore = await (await fixture.Client.SendAsync(countBeforeReq)).Content.ReadFromJsonAsync<UnreadCountDto>(JsonOptions);
        Assert.True(countBefore!.UnreadCount >= 2);

        // userB unread count before
        using var userBBeforeReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/notifications/unread-count", tokenB);
        var userBBefore = await (await fixture.Client.SendAsync(userBBeforeReq)).Content.ReadFromJsonAsync<UnreadCountDto>(JsonOptions);
        Assert.True(userBBefore!.UnreadCount >= 1);

        // userA cannot mark userB's notification as read
        using var crossMarkReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/notifications/{userBNotif1}/read", tokenA);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(crossMarkReq)).StatusCode);

        // userA marks one of his notifications as read
        using var markOneReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/notifications/{userANotif1}/read", tokenA);
        var markOneResp = await fixture.Client.SendAsync(markOneReq);
        Assert.Equal(HttpStatusCode.OK, markOneResp.StatusCode);
        var markOnePayload = await markOneResp.Content.ReadFromJsonAsync<NotificationActionResponse>(JsonOptions);
        Assert.True(markOnePayload!.Notification.IsRead);
        Assert.Equal(countBefore.UnreadCount - 1, markOnePayload.UnreadCount);

        // userA marks all his notifications as read
        using var markAllReq = CreateAuthorizedRequest(HttpMethod.Patch, "/api/notifications/read-all", tokenA);
        var markAllResp = await fixture.Client.SendAsync(markAllReq);
        Assert.Equal(HttpStatusCode.OK, markAllResp.StatusCode);
        var markAllPayload = await markAllResp.Content.ReadFromJsonAsync<MarkAllNotificationsReadResponse>(JsonOptions);
        Assert.Equal(0, markAllPayload!.UnreadCount);
        Assert.True(markAllPayload.MarkedCount >= 1);

        // userB's unread count must be untouched
        using var userBAfterReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/notifications/unread-count", tokenB);
        var userBAfter = await (await fixture.Client.SendAsync(userBAfterReq)).Content.ReadFromJsonAsync<UnreadCountDto>(JsonOptions);
        Assert.Equal(userBBefore.UnreadCount, userBAfter!.UnreadCount);

        // Latest notifications for userA returns his items
        using var latestReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/notifications/latest?limit=5", tokenA);
        var latestResp = await fixture.Client.SendAsync(latestReq);
        Assert.Equal(HttpStatusCode.OK, latestResp.StatusCode);
        var latestItems = await latestResp.Content.ReadFromJsonAsync<List<NotificationDto>>(JsonOptions);
        Assert.NotNull(latestItems);
        Assert.All(latestItems!, n => Assert.Equal(userA.Id, n.UserId));
        Assert.Contains(latestItems!, n => n.NotificationId == userANotif2 && n.IsRead);

        // Preferences update: cross-user rejected, own persisted
        using var crossPrefReq = CreateAuthorizedRequest(HttpMethod.Put, $"/api/users/{userB.Id}/notification-preferences", tokenA);
        crossPrefReq.Content = JsonContent.Create(new UpdateNotificationPreferenceRequest(false, true));
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(crossPrefReq)).StatusCode);

        using var ownPrefReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/notifications/preferences", tokenA);
        ownPrefReq.Content = JsonContent.Create(new UpdateNotificationPreferenceRequest(false, true));
        var ownPrefResp = await fixture.Client.SendAsync(ownPrefReq);
        Assert.Equal(HttpStatusCode.OK, ownPrefResp.StatusCode);
        var prefDto = await ownPrefResp.Content.ReadFromJsonAsync<UserNotificationPreferenceDto>(JsonOptions);
        Assert.False(prefDto!.EmailNotifications);
        Assert.True(prefDto.SmsNotifications);
    }

    [Fact]
    public async Task M10_Alerts_Transitions_Scope_AndAudit()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin, skip: 0);
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin, skip: 0);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer, skip: 1);
        var ownZoneId = zoneAdmin.ZoneId!.Value;
        var otherZoneId = await GetDifferentZoneIdAsync(ownZoneId);

        int ownZoneAlertId, otherZoneAlertId;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var a1 = new Alert { ZoneId = ownZoneId, Title = "Zone1 High Load", Severity = "Critical", Status = "Open" };
            var a2 = new Alert { ZoneId = otherZoneId, Title = "Zone2 Voltage Drop", Severity = "Warning", Status = "Open" };
            db.Alerts.AddRange(a1, a2);
            await db.SaveChangesAsync();
            ownZoneAlertId = a1.AlertId;
            otherZoneAlertId = a2.AlertId;
        }

        var zone1Token = await LoginAndGetTokenAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var enterpriseToken = await LoginAndGetTokenAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        // Consumer denied
        using var consumerReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{ownZoneAlertId}/acknowledge", consumerToken);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(consumerReq)).StatusCode);

        // ZoneAdmin cannot transition another zone's alert
        using var crossZoneReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{otherZoneAlertId}/acknowledge", zone1Token);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(crossZoneReq)).StatusCode);

        // ZoneAdmin acknowledges own zone alert
        using var ackReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{ownZoneAlertId}/acknowledge", zone1Token);
        var ackResp = await fixture.Client.SendAsync(ackReq);
        Assert.Equal(HttpStatusCode.OK, ackResp.StatusCode);
        var ackAlert = await ackResp.Content.ReadFromJsonAsync<AlertDto>(JsonOptions);
        Assert.Equal("Acknowledged", ackAlert!.Status);

        // Enterprise Admin resolves alert
        using var resolveReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{ownZoneAlertId}/resolve", enterpriseToken);
        var resolveResp = await fixture.Client.SendAsync(resolveReq);
        Assert.Equal(HttpStatusCode.OK, resolveResp.StatusCode);
        var resolvedAlert = await resolveResp.Content.ReadFromJsonAsync<AlertDto>(JsonOptions);
        Assert.Equal("Resolved", resolvedAlert!.Status);

        // Resolved -> Acknowledged transition rejected (409)
        using var invalidTransitionReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{ownZoneAlertId}/acknowledge", enterpriseToken);
        Assert.Equal(HttpStatusCode.Conflict, (await fixture.Client.SendAsync(invalidTransitionReq)).StatusCode);

        // Audit logs recorded for transitions
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var auditCount = await db.AuditLogs
                .AsNoTracking()
                .CountAsync(l => l.Action == "Alert.StatusChange" && l.Resource == $"Alert:{ownZoneAlertId}" && l.Status == "Success");
            Assert.Equal(2, auditCount);
        }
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

    private async Task<int> GetDifferentZoneIdAsync(int excludeZoneId)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        return await db.Zones.AsNoTracking().Where(z => z.ZoneId != excludeZoneId).Select(z => z.ZoneId).FirstAsync();
    }

    private async Task<string> LoginAndGetTokenAsync(string email, string password)
    {
        var resp = await fixture.Client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var payload = await resp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(payload);
        return payload!.AccessToken;
    }

    private static HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string url, string token)
    {
        var request = new HttpRequestMessage(method, url);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
