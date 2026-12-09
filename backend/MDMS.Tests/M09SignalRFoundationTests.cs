using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.API.Realtime;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace MDMS.Tests;

public sealed class M09SignalRUnitTests
{
    [Fact]
    public void SignalROptions_Validation_AcceptsValidDefaultsAndRejectsInvalidValues()
    {
        var valid = new SignalROptions();
        Assert.True(SignalROptions.TryValidate(valid, out var error));
        Assert.Equal(string.Empty, error);

        Assert.False(SignalROptions.TryValidate(new SignalROptions { HubPath = "hubs/mdms" }, out _));
        Assert.False(SignalROptions.TryValidate(new SignalROptions { HubPath = string.Empty }, out _));
        Assert.False(SignalROptions.TryValidate(new SignalROptions { PollingFallbackIntervalSeconds = 0 }, out _));
        Assert.False(SignalROptions.TryValidate(new SignalROptions { PollingFallbackIntervalSeconds = 301 }, out _));
    }

    [Fact]
    public void MdmsHub_ResolveGroupForUser_AssignsExpectedScopedGroup()
    {
        Assert.Equal(
            "role:EnterpriseAdmin",
            MdmsHub.ResolveGroupForUser(new CurrentUserContext(1, MdmsRoles.EnterpriseAdmin, null, "Active")));

        Assert.Equal(
            "zone:3",
            MdmsHub.ResolveGroupForUser(new CurrentUserContext(2, MdmsRoles.ZoneAdmin, 3, "Active")));

        Assert.Equal(
            "user:42",
            MdmsHub.ResolveGroupForUser(new CurrentUserContext(42, MdmsRoles.Consumer, 1, "Active")));

        // ZoneAdmin without ZoneId must not be assigned any group.
        Assert.Null(
            MdmsHub.ResolveGroupForUser(new CurrentUserContext(2, MdmsRoles.ZoneAdmin, null, "Active")));

        // Unknown role must not be assigned any group.
        Assert.Null(
            MdmsHub.ResolveGroupForUser(new CurrentUserContext(99, "UnknownRole", 1, "Active")));
    }

    [Fact]
    public void SignalRRealtimeNotifier_ResolveTargetGroups_RoutesOnlyToAuthorizedScopes()
    {
        var now = DateTime.UtcNow;
        var corr = Guid.NewGuid();

        Assert.Equal(
            ["role:EnterpriseAdmin"],
            SignalRRealtimeNotifier.ResolveTargetGroups(
                new RealtimeInvalidationEvent("AlertCreated", "Enterprise", null, 10, now, corr)));

        Assert.Equal(
            ["role:EnterpriseAdmin", "zone:2"],
            SignalRRealtimeNotifier.ResolveTargetGroups(
                new RealtimeInvalidationEvent("ReadingIngested", "Meter", 2, 100, now, corr)));

        Assert.Equal(
            ["role:EnterpriseAdmin", "zone:4"],
            SignalRRealtimeNotifier.ResolveTargetGroups(
                new RealtimeInvalidationEvent("AlertCreated", "Zone", 4, 55, now, corr)));

        Assert.Equal(
            ["role:EnterpriseAdmin", "user:17"],
            SignalRRealtimeNotifier.ResolveTargetGroups(
                new RealtimeInvalidationEvent("BillGenerated", "User", 17, 200, now, corr)));

        Assert.Equal(
            ["user:17"],
            SignalRRealtimeNotifier.ResolveTargetGroups(
                new RealtimeInvalidationEvent("NotificationCreated", "User", 17, 300, now, corr)));

        Assert.Equal(
            ["user:17"],
            SignalRRealtimeNotifier.ResolveTargetGroups(
                new RealtimeInvalidationEvent("ReadingIngested", "User", 17, 100, now, corr)));

        // Missing ScopeId or unknown ScopeType must produce empty targets (never Clients.All).
        Assert.Empty(SignalRRealtimeNotifier.ResolveTargetGroups(
            new RealtimeInvalidationEvent("ReadingIngested", "Meter", null, 100, now, corr)));
        Assert.Empty(SignalRRealtimeNotifier.ResolveTargetGroups(
            new RealtimeInvalidationEvent("BillGenerated", "User", 0, 200, now, corr)));
        Assert.Empty(SignalRRealtimeNotifier.ResolveTargetGroups(
            new RealtimeInvalidationEvent("Something", "UnknownScope", 1, 1, now, corr)));
    }

    [Fact]
    public void SignalRInvalidationMessage_SerializesMinimalPayloadOnly()
    {
        var occurredAt = new DateTime(2026, 12, 9, 10, 0, 0, DateTimeKind.Utc);
        var message = new SignalRInvalidationMessage(
            EventType: RealtimeConstants.EventTypes.BillGenerated,
            ScopeType: RealtimeConstants.Scopes.User,
            ScopeId: 12,
            EntityId: 345,
            OccurredAtUtc: occurredAt);

        var json = JsonSerializer.Serialize(message, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var propertyNames = root.EnumerateObject().Select(p => p.Name).OrderBy(n => n).ToArray();
        Assert.Equal(
            ["entityId", "eventType", "occurredAtUtc", "scopeId", "scopeType"],
            propertyNames);

        Assert.Equal("BillGenerated", root.GetProperty("eventType").GetString());
        Assert.Equal("User", root.GetProperty("scopeType").GetString());
        Assert.Equal(12, root.GetProperty("scopeId").GetInt32());
        Assert.Equal(345, root.GetProperty("entityId").GetInt64());
    }
}

public sealed class M09SignalRIntegrationTests(M03AuthWebAppFixture fixture) : IClassFixture<M03AuthWebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public void DependencyInjection_RegistersSignalRHubAndRealtimeNotifier()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var notifier = scope.ServiceProvider.GetService<IRealtimeNotifier>();
        var hubContext = scope.ServiceProvider.GetService<IHubContext<MdmsHub, IMdmsHubClient>>();
        var signalROptions = scope.ServiceProvider.GetRequiredService<IOptions<SignalROptions>>().Value;

        Assert.NotNull(notifier);
        Assert.IsType<SignalRRealtimeNotifier>(notifier);
        Assert.NotNull(hubContext);
        Assert.Equal("/hubs/mdms", signalROptions.HubPath);
    }

    [Fact]
    public async Task HubConnection_RejectsAnonymousAndInvalidTokens_AndRestrictsQueryTokenToHubRoute()
    {
        // 1. Anonymous negotiate must fail with 401.
        using var anonResponse = await fixture.Client.PostAsync("/hubs/mdms/negotiate?negotiateVersion=1", null);
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);

        // 2. Invalid token on hub must fail to connect.
        var invalidHub = CreateHubConnection("invalid.jwt.token", useQueryStringToken: true);
        await Assert.ThrowsAnyAsync<Exception>(() => invalidHub.StartAsync());
        await invalidHub.DisposeAsync();

        // 3. Valid token passed via ?access_token= on non-hub REST endpoint must be rejected (401).
        var enterpriseLogin = await LoginAsync("vikram.kulkarni@example.com");
        using var restWithQueryToken = await fixture.Client.GetAsync(
            $"/api/auth/me?access_token={Uri.EscapeDataString(enterpriseLogin.AccessToken)}");
        Assert.Equal(HttpStatusCode.Unauthorized, restWithQueryToken.StatusCode);
    }

    [Fact]
    public async Task HubConnection_AcceptsAuthenticatedRoles_AndRoutesWithStrictScopeIsolation()
    {
        var enterpriseLogin = await LoginAsync("vikram.kulkarni@example.com");
        var zone1AdminLogin = await LoginAsync("raghavendra.kamath@example.com"); // Zone 1
        var zone2AdminLogin = await LoginAsync("meenakshi.bhat@example.com");     // Zone 2
        var activeConsumers = await GetActiveConsumerEmailsAsync(2);
        var consumer1Login = await LoginAsync(activeConsumers[0]);
        var consumer2Login = await LoginAsync(activeConsumers[1]);

        var enterpriseMessages = new ConcurrentQueue<SignalRInvalidationMessage>();
        var zone1Messages = new ConcurrentQueue<SignalRInvalidationMessage>();
        var zone2Messages = new ConcurrentQueue<SignalRInvalidationMessage>();
        var consumer1Messages = new ConcurrentQueue<SignalRInvalidationMessage>();
        var consumer2Messages = new ConcurrentQueue<SignalRInvalidationMessage>();

        await using var enterpriseHub = CreateHubConnection(enterpriseLogin.AccessToken, useQueryStringToken: true);
        await using var zone1Hub = CreateHubConnection(zone1AdminLogin.AccessToken, useQueryStringToken: false);
        await using var zone2Hub = CreateHubConnection(zone2AdminLogin.AccessToken, useQueryStringToken: true);
        await using var consumer1Hub = CreateHubConnection(consumer1Login.AccessToken, useQueryStringToken: true);
        await using var consumer2Hub = CreateHubConnection(consumer2Login.AccessToken, useQueryStringToken: false);

        enterpriseHub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => enterpriseMessages.Enqueue(m));
        zone1Hub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => zone1Messages.Enqueue(m));
        zone2Hub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => zone2Messages.Enqueue(m));
        consumer1Hub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => consumer1Messages.Enqueue(m));
        consumer2Hub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => consumer2Messages.Enqueue(m));

        await enterpriseHub.StartAsync();
        await zone1Hub.StartAsync();
        await zone2Hub.StartAsync();
        await consumer1Hub.StartAsync();
        await consumer2Hub.StartAsync();

        // Allow LongPolling OnConnectedAsync group registration to settle on TestServer.
        await Task.Delay(250);

        var notifier = fixture.Factory.Services.GetRequiredService<IRealtimeNotifier>();
        var now = DateTime.UtcNow;

        // 1. Zone 1 Meter reading invalidation -> EnterpriseAdmin + Zone 1 Admin ONLY.
        await notifier.PublishInvalidationAsync(new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.ReadingIngested,
            RealtimeConstants.Scopes.Meter,
            zone1AdminLogin.User.ZoneId!.Value,
            9001,
            now,
            Guid.NewGuid()));

        // 2. Enterprise-only invalidation -> EnterpriseAdmin ONLY.
        await notifier.PublishInvalidationAsync(new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.AlertCreated,
            RealtimeConstants.Scopes.Enterprise,
            null,
            7001,
            now,
            Guid.NewGuid()));

        // 3. Consumer 1 BillGenerated -> EnterpriseAdmin + Consumer 1 ONLY.
        await notifier.PublishInvalidationAsync(new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.BillGenerated,
            RealtimeConstants.Scopes.User,
            consumer1Login.User.UserId,
            5001,
            now,
            Guid.NewGuid()));

        // 4. Consumer 2 NotificationCreated -> Consumer 2 ONLY (not even EnterpriseAdmin).
        await notifier.PublishInvalidationAsync(new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.NotificationCreated,
            RealtimeConstants.Scopes.User,
            consumer2Login.User.UserId,
            6001,
            now,
            Guid.NewGuid()));

        await WaitUntilAsync(() =>
            enterpriseMessages.Count >= 3 &&
            zone1Messages.Count >= 1 &&
            consumer1Messages.Count >= 1 &&
            consumer2Messages.Count >= 1);

        // Give a brief settle window to ensure no unexpected cross-scope deliveries arrive.
        await Task.Delay(150);

        Assert.Equal(3, enterpriseMessages.Count);
        Assert.Contains(enterpriseMessages, m => m.EventType == "ReadingIngested" && m.EntityId == 9001);
        Assert.Contains(enterpriseMessages, m => m.EventType == "AlertCreated" && m.EntityId == 7001);
        Assert.Contains(enterpriseMessages, m => m.EventType == "BillGenerated" && m.EntityId == 5001);
        Assert.DoesNotContain(enterpriseMessages, m => m.EventType == "NotificationCreated");

        Assert.Single(zone1Messages);
        Assert.Contains(zone1Messages, m => m.EventType == "ReadingIngested" && m.ScopeId == zone1AdminLogin.User.ZoneId);

        Assert.Empty(zone2Messages);

        Assert.Single(consumer1Messages);
        Assert.Contains(consumer1Messages, m => m.EventType == "BillGenerated" && m.EntityId == 5001);

        Assert.Single(consumer2Messages);
        Assert.Contains(consumer2Messages, m => m.EventType == "NotificationCreated" && m.EntityId == 6001);
    }

    [Fact]
    public async Task HubConnection_RejectsDeactivatedAccount_EvenWithPreviouslyIssuedValidToken()
    {
        var activeConsumers = await GetActiveConsumerEmailsAsync(3);
        var consumerLogin = await LoginAsync(activeConsumers[^1]);

        // Verify connection works while active.
        await using (var activeHub = CreateHubConnection(consumerLogin.AccessToken, useQueryStringToken: true))
        {
            await activeHub.StartAsync();
            Assert.Equal(HubConnectionState.Connected, activeHub.State);
        }

        // Deactivate account directly in DB, then verify reconnect is rejected.
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            await db.Users
                .Where(u => u.Id == consumerLogin.User.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Deactivated"));
        }

        try
        {
            await using var deactivatedHub = CreateHubConnection(consumerLogin.AccessToken, useQueryStringToken: true);
            await Assert.ThrowsAnyAsync<Exception>(() => deactivatedHub.StartAsync());
        }
        finally
        {
            // Restore account status for any subsequent tests sharing the fixture.
            using var restoreScope = fixture.Factory.Services.CreateScope();
            var db = restoreScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            await db.Users
                .Where(u => u.Id == consumerLogin.User.UserId)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.Status, "Active"));
        }
    }

    private HubConnection CreateHubConnection(string accessToken, bool useQueryStringToken)
    {
        var hubUri = useQueryStringToken
            ? new Uri(fixture.Client.BaseAddress!, $"/hubs/mdms?access_token={Uri.EscapeDataString(accessToken)}")
            : new Uri(fixture.Client.BaseAddress!, "/hubs/mdms");

        return new HubConnectionBuilder()
            .WithUrl(hubUri, options =>
            {
                options.HttpMessageHandlerFactory = _ => fixture.Factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
                if (!useQueryStringToken)
                {
                    options.AccessTokenProvider = () => Task.FromResult<string?>(accessToken);
                }
            })
            .Build();
    }

    private async Task<List<string>> GetActiveConsumerEmailsAsync(int count)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var emails = await (
                from u in db.Users.AsNoTracking()
                join ur in db.UserRoles.AsNoTracking() on u.Id equals ur.UserId
                join r in db.Roles.AsNoTracking() on ur.RoleId equals r.Id
                where r.Name == MdmsRoles.Consumer && u.Status == "Active" && u.Email != null
                orderby u.Id
                select u.Email!)
            .Take(count)
            .ToListAsync();

        Assert.True(emails.Count >= count, $"Expected at least {count} active consumers in seeded DB.");
        return emails;
    }

    private async Task<LoginResponse> LoginAsync(string email)
    {
        var response = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        response.EnsureSuccessStatusCode();
        var payload = await response.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(payload);
        return payload!;
    }

    private static async Task WaitUntilAsync(Func<bool> condition, int timeoutMs = 10000)
    {
        var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
        while (DateTime.UtcNow < deadline)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(25);
        }
    }
}
