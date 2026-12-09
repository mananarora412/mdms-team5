using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Application.Retention;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.AspNetCore.SignalR;

namespace MDMS.Tests;

public class M10RetentionContractUnitTests
{
    [Fact]
    public void ComputeUtcCutoff_NormalizesUtcAndSubtractsExactDays()
    {
        var referenceUtc = new DateTime(2026, 12, 9, 10, 30, 0, DateTimeKind.Utc);
        var cutoff = RetentionPolicyHelper.ComputeUtcCutoff(referenceUtc, 365);

        Assert.Equal(DateTimeKind.Utc, cutoff.Kind);
        Assert.Equal(new DateTime(2025, 12, 9, 10, 30, 0, DateTimeKind.Utc), cutoff);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(3651)]
    public void ComputeUtcCutoff_OutOfRangeDays_Throws(int days)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            RetentionPolicyHelper.ComputeUtcCutoff(DateTime.UtcNow, days));
    }

    [Fact]
    public void ComputeActiveBillingPeriodStartUtc_UsesConfiguredBusinessTimeZone()
    {
        // 2026-11-30 20:00:00 UTC is 2026-12-01 01:30:00 IST (Asia/Kolkata, +05:30).
        // So in Asia/Kolkata, the active billing month is December 2026, starting 2026-11-30 18:30:00 UTC.
        var referenceUtc = new DateTime(2026, 11, 30, 20, 0, 0, DateTimeKind.Utc);
        var activeStartUtc = RetentionPolicyHelper.ComputeActiveBillingPeriodStartUtc(referenceUtc, "Asia/Kolkata");

        Assert.Equal(DateTimeKind.Utc, activeStartUtc.Kind);
        Assert.Equal(new DateTime(2026, 11, 30, 18, 30, 0, DateTimeKind.Utc), activeStartUtc);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(1, true)]
    [InlineData(365, true)]
    [InlineData(3650, true)]
    [InlineData(0, false)]
    [InlineData(-10, false)]
    [InlineData(3651, false)]
    public void TryValidateRetentionDays_EnforcesBounds(int? days, bool expectedValid)
    {
        var valid = RetentionPolicyHelper.TryValidateRetentionDays(days, "DataRetentionPeriod", out var error);
        Assert.Equal(expectedValid, valid);
        if (expectedValid)
        {
            Assert.Null(error);
        }
        else
        {
            Assert.False(string.IsNullOrWhiteSpace(error));
        }
    }

    [Fact]
    public void TruncateSummary_EnforcesMaxLength500()
    {
        var longSummary = new string('A', 650);
        var truncated = RetentionPolicyHelper.TruncateSummary(longSummary);

        Assert.Equal(RetentionPolicyHelper.MaxSummaryLength, truncated.Length);
        Assert.Equal(string.Empty, RetentionPolicyHelper.TruncateSummary("   "));
    }

    [Fact]
    public void RetentionSchedulerOptions_TryValidate_EnforcesBounds()
    {
        Assert.False(new RetentionSchedulerOptions().DestructiveCleanupApproved);

        var valid = new RetentionSchedulerOptions { Enabled = true, CheckIntervalHours = 24, BatchSize = 500 };
        Assert.True(RetentionSchedulerOptions.TryValidate(valid, out var okError));
        Assert.Equal(string.Empty, okError);

        var badInterval = new RetentionSchedulerOptions { CheckIntervalHours = 0, BatchSize = 500 };
        Assert.False(RetentionSchedulerOptions.TryValidate(badInterval, out _));

        var badBatch = new RetentionSchedulerOptions { CheckIntervalHours = 24, BatchSize = 5001 };
        Assert.False(RetentionSchedulerOptions.TryValidate(badBatch, out _));
    }

    [Fact]
    public void RetentionDtos_PreserveBackwardCompatibleConstructionAndPolicyState()
    {
        var now = DateTime.UtcNow;
        var result = new RetentionRunResultDto(
            DryRun: true,
            ReadingsAffected: 12,
            AuditLogsAffected: 4,
            ReadingsPreservedForBilling: 8,
            ExecutedAtUtc: now,
            Summary: "Dry-run completed.");

        Assert.True(result.DryRun);
        Assert.Null(result.DataRetentionCutoffUtc);
        Assert.Null(result.ActorUserId);

        var snapshot = new RetentionPolicySnapshot(365, 180, "Asia/Kolkata", now, "Dry-run completed.");
        Assert.True(snapshot.IsDataRetentionConfigured);
        Assert.True(snapshot.IsAuditLogRetentionConfigured);

        var disabledSnapshot = new RetentionPolicySnapshot(null, 0, "UTC", null, null);
        Assert.False(disabledSnapshot.IsDataRetentionConfigured);
        Assert.False(disabledSnapshot.IsAuditLogRetentionConfigured);
    }
}

public class M10EnterprisePolicyIntegrationTests(M10WebAppFixture fixture)
    : IClassFixture<M10WebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task AuthenticatedLogout_RecordsActorAudit_AndAnonymousLogoutDoesNotAttributeAnActor()
    {
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);
        var token = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        using (var anonymousLogout = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout"))
        {
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(anonymousLogout)).StatusCode);
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.False(await db.AuditLogs.AsNoTracking().AnyAsync(a =>
                a.Action == "Auth.Logout" && a.UserId == consumer.Id));
        }

        using var authenticatedLogout = CreateAuthorizedRequest(HttpMethod.Post, "/api/auth/logout", token);
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(authenticatedLogout)).StatusCode);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var audit = await db.AuditLogs.AsNoTracking().SingleAsync(a =>
                a.Action == "Auth.Logout" && a.UserId == consumer.Id);
            Assert.Equal($"User:{consumer.Id}", audit.Resource);
            Assert.Equal("Success", audit.Status);
            Assert.Equal(DateTimeKind.Utc, audit.Timestamp!.Value.Kind);
            Assert.Contains("stateless logout", audit.Details, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public async Task EnterpriseSettings_Authorization_EnforcesEnterpriseAdminOnly()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);
        var zoneToken = await LoginAndGetTokenAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        // Unauthenticated -> 401
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.GetAsync("/api/enterprisesettings/current")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.PutAsJsonAsync("/api/enterprisesettings/current", new UpdateEnterpriseSettingRequest(AutoLogoutTimer: 20))).StatusCode);

        // ZoneAdmin and Consumer -> 403 on read & write routes
        foreach (var token in new[] { zoneToken, consumerToken })
        {
            using var getCurrent = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/current", token);
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(getCurrent)).StatusCode);

            using var getPaged = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/paged", token);
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(getPaged)).StatusCode);

            using var putCurrent = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", token);
            putCurrent.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(AutoLogoutTimer: 20));
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(putCurrent)).StatusCode);
        }
    }

    [Fact]
    public async Task EnterpriseSettings_ValidUpdates_PersistPhase3Fields_Audit_And_SyncTariffSnapshot()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var enterpriseToken = await LoginAndGetTokenAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        // Update via PUT /api/enterprisesettings/current
        using var putCurrentReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", enterpriseToken);
        putCurrentReq.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(
            DataRetentionPeriod: 730,
            AutoLogoutTimer: 30,
            AuditLogRetention: 365,
            TimeZone: "Asia/Kolkata",
            DefaultLanguage: "en-IN",
            Currency: "inr",
            EmailNotifications: true,
            SmsNotifications: true,
            TariffMode: "fixed",
            FixedTariffRate: 6.25m,
            DateFormat: "yyyy-MM-dd"));

        var putResp = await fixture.Client.SendAsync(putCurrentReq);
        Assert.Equal(HttpStatusCode.OK, putResp.StatusCode);

        var updated = await putResp.Content.ReadFromJsonAsync<EnterpriseSettingDto>(JsonOptions);
        Assert.NotNull(updated);
        Assert.Equal(730, updated!.DataRetentionPeriod);
        Assert.Equal(30, updated.AutoLogoutTimer);
        Assert.Equal(365, updated.AuditLogRetention);
        Assert.Equal("Asia/Kolkata", updated.TimeZone);
        Assert.Equal("en-IN", updated.DefaultLanguage);
        Assert.Equal("INR", updated.Currency);
        Assert.True(updated.EmailNotifications);
        Assert.True(updated.Smsnotifications);
        Assert.Equal("Fixed", updated.TariffMode);
        Assert.Equal(6.25m, updated.FixedTariffRate);
        Assert.Equal("yyyy-MM-dd", updated.DateFormat);

        // Verify GET /api/enterprisesettings/paged also returns all Phase 3 fields
        using var pagedReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/paged?page=1&pageSize=10", enterpriseToken);
        var pagedResp = await fixture.Client.SendAsync(pagedReq);
        Assert.Equal(HttpStatusCode.OK, pagedResp.StatusCode);
        var paged = await pagedResp.Content.ReadFromJsonAsync<PagedResult<EnterpriseSettingDto>>(JsonOptions);
        Assert.NotNull(paged);
        Assert.Contains(paged!.Items, item => item.SettingId == updated.SettingId && item.TariffMode == "Fixed" && item.DateFormat == "yyyy-MM-dd");

        // Verify ITariffSnapshotProvider reflects updated EnterpriseSettings
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var tariffProvider = scope.ServiceProvider.GetRequiredService<ITariffSnapshotProvider>();
            var (snapshot, currency, timeZoneId) = await tariffProvider.GetActiveBillingContextAsync();
            Assert.Equal(TariffMode.Fixed, snapshot.Mode);
            Assert.Equal(6.25m, snapshot.FixedTariffRatePerKwh);
            Assert.Equal("INR", currency);
            Assert.Equal("Asia/Kolkata", timeZoneId);

            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var auditExists = await db.AuditLogs
                .AsNoTracking()
                .AnyAsync(a =>
                    a.UserId == enterpriseAdmin.Id &&
                    a.Action == "EnterpriseSetting.Update" &&
                    a.Status == "Success" &&
                    a.Details != null &&
                    a.Details.Contains("TariffMode=Fixed"));
            Assert.True(auditExists);
        }

        // Restore default Slab tariff settings for clean state
        using var restoreReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings", enterpriseToken);
        restoreReq.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(
            DataRetentionPeriod: 365,
            AutoLogoutTimer: 15,
            AuditLogRetention: 180,
            TimeZone: "Asia/Kolkata",
            DefaultLanguage: "English",
            Currency: "INR",
            EmailNotifications: true,
            SmsNotifications: false,
            TariffMode: "Slab",
            FixedTariffRate: 5.00m,
            DateFormat: "dd/MM/yyyy"));
        var restoreResp = await fixture.Client.SendAsync(restoreReq);
        Assert.Equal(HttpStatusCode.OK, restoreResp.StatusCode);
    }

    [Fact]
    public async Task AuthenticatedClientContext_IsAvailableAcrossRoles_AndReflectsSettingsChangesImmediately()
    {
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);
        var consumerToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);
        DateTime? activityBeforeRead;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            activityBeforeRead = await db.Users.Where(u => u.Id == consumer.Id).Select(u => u.LastActivityAtUtc).SingleAsync();
        }
        using var firstRequest = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/context", consumerToken);
        var firstResponse = await fixture.Client.SendAsync(firstRequest);
        Assert.Equal(HttpStatusCode.OK, firstResponse.StatusCode);
        var first = await firstResponse.Content.ReadFromJsonAsync<ClientConfigurationDto>(JsonOptions);
        Assert.NotNull(first);
        Assert.Equal("Asia/Kolkata", first!.TimeZone);
        Assert.Equal("INR", first.Currency);
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.Equal(activityBeforeRead, await db.Users.Where(u => u.Id == consumer.Id).Select(u => u.LastActivityAtUtc).SingleAsync());
        }

        var admin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var adminToken = await LoginAndGetTokenAsync(admin.Email!, M03AuthWebAppFixture.SeedPassword);
        using var update = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", adminToken);
        update.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(
            AutoLogoutTimer: 1, TimeZone: "America/New_York", Currency: "USD", DateFormat: "MM/dd/yyyy"));
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(update)).StatusCode);

        using var afterRequest = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/context", consumerToken);
        var afterResponse = await fixture.Client.SendAsync(afterRequest);
        Assert.Equal(HttpStatusCode.OK, afterResponse.StatusCode);
        var after = await afterResponse.Content.ReadFromJsonAsync<ClientConfigurationDto>(JsonOptions);
        Assert.NotNull(after);
        Assert.Equal(1, after!.AutoLogoutMinutes);
        Assert.Equal("America/New_York", after.TimeZone);
        Assert.Equal("USD", after.Currency);
        Assert.Equal("MM/dd/yyyy", after.DateFormat);

        using var activityRequest = CreateAuthorizedRequest(HttpMethod.Post, "/api/auth/activity", consumerToken);
        var activityResponse = await fixture.Client.SendAsync(activityRequest);
        Assert.Equal(HttpStatusCode.OK, activityResponse.StatusCode);
        var activity = await activityResponse.Content.ReadFromJsonAsync<SessionActivityResponse>(JsonOptions);
        Assert.NotNull(activity);
        Assert.Equal(1, activity!.AutoLogoutMinutes);
        Assert.True(activity.LastActivityAtUtc >= activityBeforeRead!.Value);

        // Restore defaults because integration tests share the fixture database.
        using var restore = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", adminToken);
        restore.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(
            AutoLogoutTimer: 15, TimeZone: "Asia/Kolkata", Currency: "INR", DateFormat: "dd/MM/yyyy"));
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(restore)).StatusCode);
    }

    [Fact]
    public async Task InactivityTimeout_RejectsProtectedApiAtExactBoundary()
    {
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);
        var token = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);
        var admin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var adminToken = await LoginAndGetTokenAsync(admin.Email!, M03AuthWebAppFixture.SeedPassword);

        using (var shorten = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", adminToken))
        {
            shorten.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(AutoLogoutTimer: 1));
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(shorten)).StatusCode);
        }

        using (var updateActivity = fixture.Factory.Services.CreateScope())
        {
            var db = updateActivity.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == consumer.Id);
            user.LastActivityAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        using var protectedRequest = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/me", token);
        var response = await fixture.Client.SendAsync(protectedRequest);
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Contains("session_expired", await response.Content.ReadAsStringAsync(), StringComparison.OrdinalIgnoreCase);

        using var restore = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", adminToken);
        restore.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(AutoLogoutTimer: 15));
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(restore)).StatusCode);
    }

    [Fact]
    public async Task SignalRLiveSessionValidation_AbortsConnectionAfterInactivityExpiry()
    {
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);
        var token = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);
        var admin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var adminToken = await LoginAndGetTokenAsync(admin.Email!, M03AuthWebAppFixture.SeedPassword);

        using (var setTimeout = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", adminToken))
        {
            setTimeout.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(AutoLogoutTimer: 1));
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(setTimeout)).StatusCode);
        }

        var hubUrl = new Uri(fixture.Factory.Server.BaseAddress, "/hubs/mdms");
        await using var connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options => options.AccessTokenProvider = () => Task.FromResult<string?>(token))
            .Build();
        await connection.StartAsync();

        DateTime? activityBeforeValidation;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            activityBeforeValidation = await db.Users.Where(u => u.Id == consumer.Id).Select(u => u.LastActivityAtUtc).SingleAsync();
        }
        await connection.InvokeAsync("ValidateSession");
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.Equal(activityBeforeValidation, await db.Users.Where(u => u.Id == consumer.Id).Select(u => u.LastActivityAtUtc).SingleAsync());
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var user = await db.Users.SingleAsync(u => u.Id == consumer.Id);
            user.LastActivityAtUtc = DateTime.UtcNow.AddMinutes(-1);
            await db.SaveChangesAsync();
        }

        await Assert.ThrowsAsync<HubException>(() => connection.InvokeAsync("ValidateSession"));
        Assert.Equal(HubConnectionState.Disconnected, connection.State);

        using var restore = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", adminToken);
        restore.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(AutoLogoutTimer: 15));
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(restore)).StatusCode);
    }

    [Fact]
    public async Task EnterpriseSettings_InvalidUpdates_RejectWithValidationErrors_AndDoNotPartiallyPersist()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var enterpriseToken = await LoginAndGetTokenAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        using var beforeReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/current", enterpriseToken);
        var beforeResp = await fixture.Client.SendAsync(beforeReq);
        Assert.Equal(HttpStatusCode.OK, beforeResp.StatusCode);
        var before = await beforeResp.Content.ReadFromJsonAsync<EnterpriseSettingDto>(JsonOptions);
        Assert.NotNull(before);

        int auditCountBefore;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            auditCountBefore = await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == "EnterpriseSetting.Update");
        }

        // Mix a valid change (AutoLogoutTimer: 99) with invalid policy fields
        using var invalidReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/current", enterpriseToken);
        invalidReq.Content = JsonContent.Create(new UpdateEnterpriseSettingRequest(
            DataRetentionPeriod: 0,
            AutoLogoutTimer: 99,
            AuditLogRetention: 9999,
            TimeZone: "Invalid/TimeZone_XYZ",
            Currency: "12",
            TariffMode: "Dynamic",
            FixedTariffRate: 0m,
            DateFormat: "yyyy/dd/MM"));

        var invalidResp = await fixture.Client.SendAsync(invalidReq);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResp.StatusCode);

        // Verify nothing persisted (no partial update) and no audit entry added
        using var afterReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/current", enterpriseToken);
        var after = await (await fixture.Client.SendAsync(afterReq)).Content.ReadFromJsonAsync<EnterpriseSettingDto>(JsonOptions);
        Assert.NotNull(after);
        Assert.Equal(before!.AutoLogoutTimer, after!.AutoLogoutTimer);
        Assert.Equal(before.DataRetentionPeriod, after.DataRetentionPeriod);
        Assert.Equal(before.AuditLogRetention, after.AuditLogRetention);
        Assert.Equal(before.TariffMode, after.TariffMode);
        Assert.Equal(before.DateFormat, after.DateFormat);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var auditCountAfter = await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == "EnterpriseSetting.Update");
            Assert.Equal(auditCountBefore, auditCountAfter);
        }
    }

    private async Task<User> GetSeededUserByRoleAsync(string roleName)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var roleId = await db.Roles.Where(r => r.Name == roleName).Select(r => r.Id).FirstAsync();
        var userIds = db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId);
        return await db.Users
            .AsNoTracking()
            .Where(u => userIds.Contains(u.Id) && u.Status == "Active")
            .OrderBy(u => u.Id)
            .FirstAsync();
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
