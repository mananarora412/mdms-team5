using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Tests;

public class M04AuthorizationIntegrationTests(M03AuthWebAppFixture fixture) : IClassFixture<M03AuthWebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task UnauthenticatedRequests_ToBusinessEndpoints_Return401_WhileAuthAnonymousEndpointsWork()
    {
        var protectedRoutes = new[]
        {
            "/api/zones",
            "/api/zones/paged",
            "/api/users",
            "/api/users/paged",
            "/api/meters",
            "/api/meters/paged",
            "/api/meterreadings/paged",
            "/api/bills/paged",
            "/api/billdays/paged",
            "/api/alerts/paged",
            "/api/notifications/paged",
            "/api/auditlogs/paged",
            "/api/zonesettings/paged",
            "/api/enterprisesettings",
            "/api/dashboards/enterprise",
            "/api/analytics/user-status?year=2026",
            "/api/reports/zone-comparison"
        };

        foreach (var route in protectedRoutes)
        {
            var resp = await fixture.Client.GetAsync(route);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        var logoutResp = await fixture.Client.PostAsync("/api/auth/logout", null);
        Assert.Equal(HttpStatusCode.OK, logoutResp.StatusCode);
    }

    [Fact]
    public async Task EnterpriseAdmin_CanAccessEnterpriseResources_AndIsRejectedFromConsumerDashboard()
    {
        var token = await LoginAsRoleAsync(MdmsRoles.EnterpriseAdmin);

        var zonesResp = await SendGetAsync("/api/zones", token);
        Assert.Equal(HttpStatusCode.OK, zonesResp.StatusCode);
        var zones = await zonesResp.Content.ReadFromJsonAsync<List<ZoneDto>>(JsonOptions);
        Assert.NotNull(zones);
        Assert.True(zones!.Count >= 2);

        var dashboardResp = await SendGetAsync("/api/dashboards/enterprise", token);
        Assert.Equal(HttpStatusCode.OK, dashboardResp.StatusCode);

        var auditResp = await SendGetAsync("/api/auditlogs/paged", token);
        Assert.Equal(HttpStatusCode.OK, auditResp.StatusCode);

        var reportResp = await SendGetAsync("/api/reports/zone-comparison", token);
        Assert.Equal(HttpStatusCode.OK, reportResp.StatusCode);

        var analyticsResp = await SendGetAsync("/api/analytics/consumption?scope=enterprise&timeRange=Week", token);
        Assert.Equal(HttpStatusCode.OK, analyticsResp.StatusCode);

        // EnterpriseAdmin is not a Consumer, so end-user dashboard is forbidden
        var endUserDashResp = await SendGetAsync("/api/dashboards/end-user?userId=1", token);
        Assert.Equal(HttpStatusCode.Forbidden, endUserDashResp.StatusCode);
    }

    [Fact]
    public async Task ZoneAdmin_IsScopedToAssignedZone_ForListsPaginationDetailsAndAggregates()
    {
        var zoneAdmin = await GetSeededUserByRoleAsync(MdmsRoles.ZoneAdmin);
        Assert.True(zoneAdmin.ZoneId.HasValue);
        var ownZoneId = zoneAdmin.ZoneId!.Value;
        var foreignZoneId = await GetDifferentZoneIdAsync(ownZoneId);

        var token = await LoginAsync(zoneAdmin.Email!, M03AuthWebAppFixture.SeedPassword);

        // Allowed in own zone
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/zones/{ownZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/zones/{ownZoneId}/details", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/dashboards/zone?zoneId={ownZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/reports/zone-usage?zoneId={ownZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/zonesettings/zone/{ownZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/analytics/consumption?scope=zone&scopeId={ownZoneId}&timeRange=Week", token)).StatusCode);

        // /api/zones returns only own zone
        var zonesResp = await SendGetAsync("/api/zones", token);
        Assert.Equal(HttpStatusCode.OK, zonesResp.StatusCode);
        var zones = await zonesResp.Content.ReadFromJsonAsync<List<ZoneDto>>(JsonOptions);
        Assert.Single(zones!);
        Assert.Equal(ownZoneId, zones![0].ZoneId);

        // Pagination totals for meters & users only include own zone
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var expectedOwnMetersCount = await db.Meters.CountAsync(m => m.ZoneId == ownZoneId);
        var totalMetersCount = await db.Meters.CountAsync();
        Assert.True(totalMetersCount > expectedOwnMetersCount);

        var metersPagedResp = await SendGetAsync("/api/meters/paged?pageSize=100", token);
        Assert.Equal(HttpStatusCode.OK, metersPagedResp.StatusCode);
        var metersPaged = await metersPagedResp.Content.ReadFromJsonAsync<PagedResult<MeterListItemDto>>(JsonOptions);
        Assert.Equal(expectedOwnMetersCount, metersPaged!.TotalCount);
        Assert.All(metersPaged.Items, m => Assert.Equal(ownZoneId, m.ZoneId));

        // Users paged only returns Consumer accounts in own zone
        var usersPagedResp = await SendGetAsync("/api/users/paged?pageSize=100", token);
        Assert.Equal(HttpStatusCode.OK, usersPagedResp.StatusCode);
        var usersPaged = await usersPagedResp.Content.ReadFromJsonAsync<PagedResult<UserListItemDto>>(JsonOptions);
        Assert.All(usersPaged!.Items, u =>
        {
            Assert.Equal(ownZoneId, u.ZoneId);
            Assert.Equal(MdmsRoles.Consumer, u.Role);
        });

        // Cross-zone route/query parameters are rejected with 403
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/zones/{foreignZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/meters/paged?zoneId={foreignZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/meters/zone/{foreignZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/alerts/zone/{foreignZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/dashboards/zone?zoneId={foreignZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/reports/zone-usage?zoneId={foreignZoneId}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/analytics/consumption?scope=zone&scopeId={foreignZoneId}", token)).StatusCode);

        // Enterprise-only endpoints are rejected with 403
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/zones/paged", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/auditlogs/paged", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/enterprisesettings", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/dashboards/enterprise", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/reports/zone-comparison", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/analytics/consumption?scope=enterprise", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/users/paged?role=EnterpriseAdmin", token)).StatusCode);

        // Foreign resource IDs return 404 (concealing existence)
        var foreignMeterId = await db.Meters.Where(m => m.ZoneId == foreignZoneId).Select(m => m.MeterId).FirstAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await SendGetAsync($"/api/meters/{foreignMeterId}", token)).StatusCode);
    }

    [Fact]
    public async Task Consumer_IsScopedToOwnResources_AndCannotAccessOtherConsumersOrAdminEndpoints()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var consumerRoleId = await db.Roles.Where(r => r.Name == MdmsRoles.Consumer).Select(r => r.Id).FirstAsync();
        var consumerIds = await db.UserRoles.Where(ur => ur.RoleId == consumerRoleId).Select(ur => ur.UserId).Take(2).ToListAsync();
        Assert.Equal(2, consumerIds.Count);

        var consumerA = await db.Users.FirstAsync(u => u.Id == consumerIds[0]);
        var consumerB = await db.Users.FirstAsync(u => u.Id == consumerIds[1]);

        var tokenA = await LoginAsync(consumerA.Email!, M03AuthWebAppFixture.SeedPassword);

        // Own resources succeed
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/users/{consumerA.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/dashboards/end-user?userId={consumerA.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/analytics/consumption?scope=user&scopeId={consumerA.Id}&timeRange=Week", tokenA)).StatusCode);

        var ownMetersCount = await db.Meters.CountAsync(m => m.OwnerUserId == consumerA.Id);
        var metersResp = await SendGetAsync("/api/meters/paged?pageSize=100", tokenA);
        Assert.Equal(HttpStatusCode.OK, metersResp.StatusCode);
        var metersPaged = await metersResp.Content.ReadFromJsonAsync<PagedResult<MeterListItemDto>>(JsonOptions);
        Assert.Equal(ownMetersCount, metersPaged!.TotalCount);
        Assert.All(metersPaged.Items, m => Assert.Equal(consumerA.Id, m.OwnerUserId));

        var ownBillsCount = await db.Bills.CountAsync(b => b.UserId == consumerA.Id);
        var billsResp = await SendGetAsync("/api/bills/paged?pageSize=100", tokenA);
        Assert.Equal(HttpStatusCode.OK, billsResp.StatusCode);
        var billsPaged = await billsResp.Content.ReadFromJsonAsync<PagedResult<BillListItemDto>>(JsonOptions);
        Assert.Equal(ownBillsCount, billsPaged!.TotalCount);
        Assert.All(billsPaged.Items, b => Assert.Equal(consumerA.Id, b.UserId));

        // Cross-consumer route/query tampering returns 403
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/users/{consumerB.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/users/{consumerB.Id}/notification-preferences", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/meters/user/{consumerB.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/meters/paged?userId={consumerB.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/bills/user/{consumerB.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/bills/paged?userId={consumerB.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/notifications/user/{consumerB.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/dashboards/end-user?userId={consumerB.Id}", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/analytics/consumption?scope=user&scopeId={consumerB.Id}", tokenA)).StatusCode);

        // Foreign meter/bill IDs return 404
        var foreignMeterId = await db.Meters.Where(m => m.OwnerUserId == consumerB.Id).Select(m => m.MeterId).FirstAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await SendGetAsync($"/api/meters/{foreignMeterId}", tokenA)).StatusCode);

        var foreignBillId = await db.Bills.Where(b => b.UserId == consumerB.Id).Select(b => b.BillId).FirstOrDefaultAsync();
        if (foreignBillId > 0)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await SendGetAsync($"/api/bills/{foreignBillId}", tokenA)).StatusCode);
        }

        // Admin/Zone endpoints return 403
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/zones", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/users/paged", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/alerts/paged", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/auditlogs/paged", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/dashboards/enterprise", tokenA)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync("/api/analytics/consumption?scope=enterprise", tokenA)).StatusCode);
    }

    [Fact]
    public async Task DeactivatedAccount_RoleChange_ZoneChange_AndInvalidRole_AreEnforcedAgainstDatabaseAfterTokenIssuance()
    {
        var email = $"m04.dynamic.{Guid.NewGuid():N}@example.com";
        int userId;
        int zone1Id;
        int zone2Id;

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

            var zoneIds = await db.Zones.OrderBy(z => z.ZoneId).Select(z => z.ZoneId).Take(2).ToListAsync();
            zone1Id = zoneIds[0];
            zone2Id = zoneIds[1];

            var user = new User
            {
                FullName = "Dynamic Scope User",
                Email = email,
                UserName = email,
                Status = "Active",
                ZoneId = zone1Id,
                EmailConfirmed = true,
                CreatedAt = DateTime.UtcNow
            };
            var createResult = await userManager.CreateAsync(user, M03AuthWebAppFixture.SeedPassword);
            Assert.True(createResult.Succeeded);
            await roleService.SetSingleRoleAsync(user, MdmsRoles.Consumer);
            userId = user.Id;
        }

        // Login while Consumer in Zone 1 (token has 'Consumer' claim)
        var token = await LoginAsync(email, M03AuthWebAppFixture.SeedPassword);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/zones/{zone1Id}", token)).StatusCode);

        // Promote to ZoneAdmin (Zone 1) in DB without re-issuing JWT
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
            var dbUser = await userManager.FindByIdAsync(userId.ToString());
            await roleService.SetSingleRoleAsync(dbUser!, MdmsRoles.ZoneAdmin);
        }

        // Now Zone 1 succeeds with the same token, Zone 2 is forbidden
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/zones/{zone1Id}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/zones/{zone2Id}", token)).StatusCode);

        // Move ZoneAdmin to Zone 2 in DB without re-issuing JWT
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var dbUser = await db.Users.FirstAsync(u => u.Id == userId);
            dbUser.ZoneId = zone2Id;
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/zones/{zone1Id}", token)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await SendGetAsync($"/api/zones/{zone2Id}", token)).StatusCode);

        // Remove role assignment -> 403 Forbidden
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var userRoles = await db.UserRoles.Where(ur => ur.UserId == userId).ToListAsync();
            db.UserRoles.RemoveRange(userRoles);
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await SendGetAsync($"/api/zones/{zone2Id}", token)).StatusCode);

        // Restore role and deactivate user -> 401 Unauthorized
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var dbUser = await userManager.FindByIdAsync(userId.ToString());
            await roleService.SetSingleRoleAsync(dbUser!, MdmsRoles.ZoneAdmin);
            dbUser!.Status = "Deactivated";
            await db.SaveChangesAsync();
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await SendGetAsync($"/api/zones/{zone2Id}", token)).StatusCode);
    }

    [Fact]
    public async Task PagedEndpoints_ValidateQueryParameters_AndReturn400ProblemDetails()
    {
        var token = await LoginAsRoleAsync(MdmsRoles.EnterpriseAdmin);

        Assert.Equal(HttpStatusCode.BadRequest, (await SendGetAsync("/api/meters/paged?page=0", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendGetAsync("/api/meters/paged?pageSize=101", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendGetAsync("/api/meters/paged?sortBy=invalidField", token)).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await SendGetAsync("/api/bills/paged?from=2026-05-01&to=2026-04-01", token)).StatusCode);
    }

    private async Task<string> LoginAsRoleAsync(string roleName)
    {
        var user = await GetSeededUserByRoleAsync(roleName);
        return await LoginAsync(user.Email!, M03AuthWebAppFixture.SeedPassword);
    }

    private async Task<User> GetSeededUserByRoleAsync(string roleName)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var roleId = await db.Roles.Where(r => r.Name == roleName).Select(r => r.Id).FirstAsync();
        var userId = await db.UserRoles.Where(ur => ur.RoleId == roleId).Select(ur => ur.UserId).FirstAsync();
        return await db.Users.FirstAsync(u => u.Id == userId);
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
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        var login = await resp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);
        return login!.AccessToken;
    }

    private async Task<HttpResponseMessage> SendGetAsync(string url, string bearerToken)
    {
        using var req = new HttpRequestMessage(HttpMethod.Get, url);
        req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
        return await fixture.Client.SendAsync(req);
    }
}
