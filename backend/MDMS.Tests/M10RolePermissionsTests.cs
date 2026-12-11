using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Application.Security;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Tests;

public class M10RolePermissionCatalogUnitTests
{
    [Fact]
    public void Catalog_DefinesSupportedRoles_ProtectedRules_And_RejectsUnknowns()
    {
        Assert.Equal(3, RolePermissionCatalog.SupportedRoles.Count);
        Assert.True(RolePermissionCatalog.IsSupportedRole("enterpriseadmin", out var canonical));
        Assert.Equal(MdmsRoles.EnterpriseAdmin, canonical);
        Assert.False(RolePermissionCatalog.IsSupportedRole("SuperAdmin", out _));

        // Lockout protection on EnterpriseAdmin governance keys
        Assert.True(RolePermissionCatalog.TryGetRule(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.PoliciesManage, out var policiesRule));
        Assert.True(policiesRule.DefaultGranted);
        Assert.False(policiesRule.IsEditable);

        Assert.True(RolePermissionCatalog.TryGetRule(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.PermissionsManage, out var permsRule));
        Assert.True(permsRule.DefaultGranted);
        Assert.False(permsRule.IsEditable);

        // Escalation protection on ZoneAdmin Enterprise-only keys
        Assert.True(RolePermissionCatalog.TryGetRule(MdmsRoles.ZoneAdmin, RolePermissionKeys.BillingGenerate, out var zoneBillRule));
        Assert.False(zoneBillRule.DefaultGranted);
        Assert.False(zoneBillRule.IsEditable);

        // Unsupported role-permission combination rejected
        Assert.False(RolePermissionCatalog.TryGetRule(MdmsRoles.Consumer, RolePermissionKeys.PoliciesManage, out _));
        Assert.False(RolePermissionCatalog.TryGetRule(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.PaymentsPay, out _));
    }
}

public class M10RolePermissionsIntegrationTests(M10WebAppFixture fixture)
    : IClassFixture<M10WebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task Matrix_Management_EnforcesEnterpriseOnly_Protection_Atomicity_And_Audit()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);

        var enterpriseToken = await LoginAndGetTokenAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var zoneToken = await LoginAndGetTokenAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        // Unauthenticated -> 401; ZoneAdmin & Consumer -> 403
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.GetAsync("/api/enterprisesettings/permissions")).StatusCode);
        foreach (var token in new[] { zoneToken, consumerToken })
        {
            using var getReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/permissions", token);
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(getReq)).StatusCode);

            using var putReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", token);
            putReq.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
                new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.CommandsBulkSubmit, false)
            ]));
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(putReq)).StatusCode);
        }

        // EnterpriseAdmin GET matrix
        using var adminGetReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/permissions", enterpriseToken);
        var getResp = await fixture.Client.SendAsync(adminGetReq);
        Assert.Equal(HttpStatusCode.OK, getResp.StatusCode);
        var matrix = await getResp.Content.ReadFromJsonAsync<RolePermissionMatrixDto>(JsonOptions);
        Assert.NotNull(matrix);
        Assert.Equal(3, matrix!.Roles.Count);
        Assert.Equal(RolePermissionCatalog.DefaultEntries.Count, matrix.Permissions.Count);

        int auditCountBefore;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            auditCountBefore = await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == "RolePermissions.Update");
        }

        // Invalid batch (mixes valid change with protected EnterpriseAdmin lockout, escalation, duplicate, and unknown key)
        // Must reject atomically without partial persistence or success audit.
        using var invalidPutReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken);
        invalidPutReq.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.CommandsBulkSubmit, false),
            new RolePermissionItemUpdate(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.PermissionsManage, false),
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.BillingGenerate, true),
            new RolePermissionItemUpdate(MdmsRoles.Consumer, "unknown.key", true),
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.CommandsBulkSubmit, false)
        ]));
        var invalidResp = await fixture.Client.SendAsync(invalidPutReq);
        Assert.Equal(HttpStatusCode.BadRequest, invalidResp.StatusCode);

        // Verify ZoneAdmin commands.bulk.submit remained true (no partial persist) and no audit written
        using var verifyAfterFailReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/enterprisesettings/permissions", enterpriseToken);
        var afterFail = await (await fixture.Client.SendAsync(verifyAfterFailReq)).Content.ReadFromJsonAsync<RolePermissionMatrixDto>(JsonOptions);
        Assert.True(afterFail!.Permissions.Single(p => p.RoleName == MdmsRoles.ZoneAdmin && p.PermissionKey == RolePermissionKeys.CommandsBulkSubmit).IsGranted);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var auditCountAfterFail = await db.AuditLogs.AsNoTracking().CountAsync(a => a.Action == "RolePermissions.Update");
            Assert.Equal(auditCountBefore, auditCountAfterFail);
        }

        // Valid update: revoke ZoneAdmin alerts.acknowledge, preserve unrelated entries, verify audit
        using var validPutReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken);
        validPutReq.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsAcknowledge, false)
        ]));
        var validResp = await fixture.Client.SendAsync(validPutReq);
        Assert.Equal(HttpStatusCode.OK, validResp.StatusCode);
        var updatedMatrix = await validResp.Content.ReadFromJsonAsync<RolePermissionMatrixDto>(JsonOptions);
        Assert.False(updatedMatrix!.Permissions.Single(p => p.RoleName == MdmsRoles.ZoneAdmin && p.PermissionKey == RolePermissionKeys.AlertsAcknowledge).IsGranted);
        Assert.True(updatedMatrix.Permissions.Single(p => p.RoleName == MdmsRoles.ZoneAdmin && p.PermissionKey == RolePermissionKeys.AlertsResolve).IsGranted);

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var latestAudit = await db.AuditLogs
                .AsNoTracking()
                .Where(a => a.Action == "RolePermissions.Update" && a.UserId == enterpriseAdmin.Id && a.Status == "Success")
                .OrderByDescending(a => a.LogId)
                .FirstOrDefaultAsync();
            Assert.NotNull(latestAudit);
            Assert.Contains("ZoneAdmin:alerts.acknowledge(True->False)", latestAudit!.Details);
        }

        // Restore default
        using var restoreReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken);
        restoreReq.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsAcknowledge, true)
        ]));
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(restoreReq)).StatusCode);
    }

    [Fact]
    public async Task Permission_Revocation_And_Restoration_TakeEffect_Immediately_On_Next_Request()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);

        var enterpriseToken = await LoginAndGetTokenAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var zoneToken = await LoginAndGetTokenAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        // Seed an Open alert in ZoneAdmin's zone and a Consumer meter
        int zoneAlertId;
        int otherZoneAlertId;
        int zoneMeterId;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var ownZoneId = zoneAdmin.ZoneId!.Value;
            var otherZoneId = await db.Zones.AsNoTracking().Where(z => z.ZoneId != ownZoneId).Select(z => z.ZoneId).FirstAsync();
            zoneMeterId = await db.Meters.AsNoTracking().Where(m => m.ZoneId == ownZoneId && m.Status == "Active").Select(m => m.MeterId).FirstAsync();

            var a1 = new Alert { ZoneId = ownZoneId, MeterId = zoneMeterId, Title = "M10.2 Own Alert", Severity = "Warning", Status = "Open", CreatedAt = DateTime.UtcNow };
            var a2 = new Alert { ZoneId = otherZoneId, Title = "M10.2 Foreign Alert", Severity = "Warning", Status = "Open", CreatedAt = DateTime.UtcNow };
            db.Alerts.AddRange(a1, a2);
            await db.SaveChangesAsync();
            zoneAlertId = a1.AlertId;
            otherZoneAlertId = a2.AlertId;
        }

        // 1. Revoke ZoneAdmin alerts.acknowledge & Consumer payments.history.view
        using (var revokeReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken))
        {
            revokeReq.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
                new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsAcknowledge, false),
                new RolePermissionItemUpdate(MdmsRoles.Consumer, RolePermissionKeys.PaymentsHistoryView, false)
            ]));
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(revokeReq)).StatusCode);
        }

        // 2. Verify /api/auth/me & /api/profile immediately reflect revoked effectivePermissions using existing JWT
        using (var meReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/auth/me", zoneToken))
        {
            var me = await (await fixture.Client.SendAsync(meReq)).Content.ReadFromJsonAsync<AuthUserDto>(JsonOptions);
            Assert.NotNull(me?.EffectivePermissions);
            Assert.False(me!.EffectivePermissions![RolePermissionKeys.AlertsAcknowledge]);
            Assert.True(me.EffectivePermissions[RolePermissionKeys.AlertsResolve]);
        }

        using (var profileReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/profile", consumerToken))
        {
            var profile = await (await fixture.Client.SendAsync(profileReq)).Content.ReadFromJsonAsync<UserProfileDto>(JsonOptions);
            Assert.NotNull(profile?.EffectivePermissions);
            Assert.False(profile!.EffectivePermissions![RolePermissionKeys.PaymentsHistoryView]);
        }

        // 3. Verify backend operations immediately enforce 403 Forbidden
        using (var ackReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{zoneAlertId}/acknowledge", zoneToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(ackReq)).StatusCode);
        }

        using (var payHistReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/payments/paged?page=1&pageSize=10", consumerToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(payHistReq)).StatusCode);
        }

        // 4. Restore permissions -> subsequent request immediately succeeds, while cross-zone still fails 403
        using (var restoreReq = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken))
        {
            restoreReq.Content = JsonContent.Create(new UpdateRolePermissionsRequest([
                new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsAcknowledge, true),
                new RolePermissionItemUpdate(MdmsRoles.Consumer, RolePermissionKeys.PaymentsHistoryView, true)
            ]));
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(restoreReq)).StatusCode);
        }

        using (var ackRestoredReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{zoneAlertId}/acknowledge", zoneToken))
        {
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(ackRestoredReq)).StatusCode);
        }

        using (var crossZoneReq = CreateAuthorizedRequest(HttpMethod.Patch, $"/api/alerts/{otherZoneAlertId}/acknowledge", zoneToken))
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(crossZoneReq)).StatusCode);
        }

        using (var payHistRestoredReq = CreateAuthorizedRequest(HttpMethod.Get, "/api/payments/paged?page=1&pageSize=10", consumerToken))
        {
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(payHistRestoredReq)).StatusCode);
        }
    }

    [Fact]
    public async Task RevokedEditablePermissions_DenyTheirProtectedApiOperations()
    {
        var enterpriseAdmin = await GetSeededUserByRoleAsync(MdmsRoles.EnterpriseAdmin);
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        var consumer = await GetSeededUserByRoleAsync(MdmsRoles.Consumer);
        var enterpriseToken = await LoginAndGetTokenAsync(enterpriseAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var zoneToken = await LoginAndGetTokenAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);
        var consumerToken = await LoginAndGetTokenAsync(consumer.Email!, M03AuthWebAppFixture.SeedPassword);

        var editablePermissions = new[]
        {
            new RolePermissionItemUpdate(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.BillingGenerate, false),
            new RolePermissionItemUpdate(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.BillingTariffManage, false),
            new RolePermissionItemUpdate(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.RetentionExecute, false),
            new RolePermissionItemUpdate(MdmsRoles.EnterpriseAdmin, RolePermissionKeys.ReportsExport, false),
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.CommandsBulkSubmit, false),
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsAcknowledge, false),
            new RolePermissionItemUpdate(MdmsRoles.ZoneAdmin, RolePermissionKeys.AlertsResolve, false),
            new RolePermissionItemUpdate(MdmsRoles.Consumer, RolePermissionKeys.PaymentsPay, false),
            new RolePermissionItemUpdate(MdmsRoles.Consumer, RolePermissionKeys.PaymentsHistoryView, false),
            new RolePermissionItemUpdate(MdmsRoles.Consumer, RolePermissionKeys.PaymentsReceiptDownload, false)
        };
        using (var update = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken))
        {
            update.Content = JsonContent.Create(new UpdateRolePermissionsRequest(editablePermissions));
            Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(update)).StatusCode);
        }

        await AssertForbiddenAsync(HttpMethod.Post, "/api/billing/generate", enterpriseToken,
            new GenerateBillsRequest("2026-11", DryRun: true));
        await AssertForbiddenAsync(HttpMethod.Put, "/api/enterprisesettings/current", enterpriseToken,
            new UpdateEnterpriseSettingRequest(TariffMode: "Fixed", FixedTariffRate: 5m));
        await AssertForbiddenAsync(HttpMethod.Post, "/api/meter-commands/bulk", zoneToken,
            new SubmitBulkCommandRequest("PingMeter", [1]));
        await AssertForbiddenAsync(HttpMethod.Patch, "/api/alerts/999999/acknowledge", zoneToken,
            new UpdateAlertStatusRequest("Acknowledged"));
        await AssertForbiddenAsync(HttpMethod.Patch, "/api/alerts/999999/resolve", zoneToken,
            new UpdateAlertStatusRequest("Resolved"));
        await AssertForbiddenAsync(HttpMethod.Post, "/api/enterprisesettings/retention/run", enterpriseToken,
            new RetentionRunRequest(DryRun: true));
        using (var export = CreateAuthorizedRequest(HttpMethod.Get, "/api/reports/zone-comparison/export?timeRange=Month&format=csv", enterpriseToken))
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(export)).StatusCode);
        await AssertForbiddenAsync(HttpMethod.Post, "/api/bills/999999/payments/order", consumerToken,
            new CreatePaymentOrderRequest("Mock", "UPI", "permission-test-order-123"));
        using (var history = CreateAuthorizedRequest(HttpMethod.Get, "/api/payments/paged?page=1&pageSize=10", consumerToken))
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(history)).StatusCode);
        using (var receipt = CreateAuthorizedRequest(HttpMethod.Get, "/api/payments/999999/receipt", consumerToken))
            Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(receipt)).StatusCode);

        using var restore = CreateAuthorizedRequest(HttpMethod.Put, "/api/enterprisesettings/permissions", enterpriseToken);
        restore.Content = JsonContent.Create(new UpdateRolePermissionsRequest(editablePermissions
            .Select(item => item with { IsGranted = true }).ToArray()));
        Assert.Equal(HttpStatusCode.OK, (await fixture.Client.SendAsync(restore)).StatusCode);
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

    private async Task AssertForbiddenAsync<TRequest>(HttpMethod method, string url, string token, TRequest payload)
    {
        using var request = CreateAuthorizedRequest(method, url, token);
        request.Content = JsonContent.Create(payload);
        Assert.Equal(HttpStatusCode.Forbidden, (await fixture.Client.SendAsync(request)).StatusCode);
    }
}
