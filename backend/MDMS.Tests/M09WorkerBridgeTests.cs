using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using MDMS.Worker.Extensions;
using MDMS.Worker.Realtime;
using Microsoft.AspNetCore.Http.Connections;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace MDMS.Tests;

public sealed class M09WorkerBridgeUnitTests
{
    [Fact]
    public void InternalRealtimeOptions_Validation_AcceptsValidAndRejectsInvalid()
    {
        Assert.True(InternalRealtimeOptions.TryValidate(new InternalRealtimeOptions(), out _));

        Assert.False(InternalRealtimeOptions.TryValidate(
            new InternalRealtimeOptions { ApiBaseUrl = "not-a-uri" }, out _));
        Assert.False(InternalRealtimeOptions.TryValidate(
            new InternalRealtimeOptions { ApiBaseUrl = "ftp://localhost:5175" }, out _));
        Assert.False(InternalRealtimeOptions.TryValidate(
            new InternalRealtimeOptions { RequestTimeoutSeconds = 0 }, out _));
        Assert.False(InternalRealtimeOptions.TryValidate(
            new InternalRealtimeOptions { RequestTimeoutSeconds = 61 }, out _));
    }

    [Fact]
    public async Task HttpRealtimeNotifier_SendsExpectedRequest_WithHeaderAndPayload()
    {
        HttpRequestMessage? captured = null;
        string? capturedBody = null;

        var handler = new StubHttpMessageHandler(async (req, ct) =>
        {
            captured = req;
            capturedBody = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });

        using var httpClient = new HttpClient(handler) { BaseAddress = new Uri("http://localhost:5175/") };
        var options = Options.Create(new InternalRealtimeOptions
        {
            Enabled = true,
            ApiBaseUrl = "http://localhost:5175",
            InternalApiKey = "test-internal-secret-key",
            RequestTimeoutSeconds = 5
        });

        var notifier = new HttpRealtimeNotifier(httpClient, options, NullLogger<HttpRealtimeNotifier>.Instance);
        var evt = new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.CommandStatusChanged,
            RealtimeConstants.Scopes.Zone,
            2,
            44,
            new DateTime(2026, 12, 9, 11, 0, 0, DateTimeKind.Utc),
            Guid.NewGuid());

        await notifier.PublishInvalidationAsync(evt);

        Assert.NotNull(captured);
        Assert.Equal(HttpMethod.Post, captured!.Method);
        Assert.Equal("http://localhost:5175/internal/realtime/invalidate", captured.RequestUri!.ToString());
        Assert.True(captured.Headers.TryGetValues(InternalRealtimeOptions.HeaderName, out var keys));
        Assert.Equal("test-internal-secret-key", Assert.Single(keys));
        Assert.NotNull(capturedBody);
        Assert.Contains("CommandStatusChanged", capturedBody, StringComparison.Ordinal);
    }

    [Fact]
    public async Task HttpRealtimeNotifier_HandlesOutageTimeoutAndRejectedResponses_AndPropagatesCallerCancellation()
    {
        var options = Options.Create(new InternalRealtimeOptions
        {
            Enabled = true,
            ApiBaseUrl = "http://localhost:5175",
            InternalApiKey = "secret-key",
            RequestTimeoutSeconds = 5
        });

        var evt = new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.ReadingIngested,
            RealtimeConstants.Scopes.Meter,
            1,
            10,
            DateTime.UtcNow,
            Guid.NewGuid());

        // 1. Outage (HttpRequestException) -> does not throw.
        using (var client = new HttpClient(new StubHttpMessageHandler((_, _) => throw new HttpRequestException("Connection refused")))
        {
            BaseAddress = new Uri("http://localhost:5175/")
        })
        {
            var notifier = new HttpRealtimeNotifier(client, options, NullLogger<HttpRealtimeNotifier>.Instance);
            await notifier.PublishInvalidationAsync(evt);
        }

        // 2. Timeout (TaskCanceledException without caller cancellation) -> does not throw.
        using (var client = new HttpClient(new StubHttpMessageHandler((_, _) => throw new TaskCanceledException("Timed out")))
        {
            BaseAddress = new Uri("http://localhost:5175/")
        })
        {
            var notifier = new HttpRealtimeNotifier(client, options, NullLogger<HttpRealtimeNotifier>.Instance);
            await notifier.PublishInvalidationAsync(evt, CancellationToken.None);
        }

        // 3. Rejected response (401 / 500) -> does not throw.
        using (var client = new HttpClient(new StubHttpMessageHandler((_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized))))
        {
            BaseAddress = new Uri("http://localhost:5175/")
        })
        {
            var notifier = new HttpRealtimeNotifier(client, options, NullLogger<HttpRealtimeNotifier>.Instance);
            await notifier.PublishInvalidationAsync(evt);
        }

        // 4. Caller cancellation -> propagates OperationCanceledException.
        using (var client = new HttpClient(new StubHttpMessageHandler((_, ct) => Task.FromCanceled<HttpResponseMessage>(ct)))
        {
            BaseAddress = new Uri("http://localhost:5175/")
        })
        {
            var notifier = new HttpRealtimeNotifier(client, options, NullLogger<HttpRealtimeNotifier>.Instance);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => notifier.PublishInvalidationAsync(evt, cts.Token));
        }
    }

    [Fact]
    public void WorkerDi_RegistersHttpRealtimeNotifier_WithoutApiOrCurrentUserDependency()
    {
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = "Host=localhost;Port=5432;Database=mdms_worker_di_unused;Username=postgres;Password=postgres",
                ["InternalRealtime:ApiBaseUrl"] = "http://localhost:5175",
                ["InternalRealtime:InternalApiKey"] = "worker-test-key",
                ["InternalRealtime:RequestTimeoutSeconds"] = "5"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        services.AddMdmsWorkerServices(config);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var notifier = scope.ServiceProvider.GetRequiredService<IRealtimeNotifier>();
        Assert.IsType<HttpRealtimeNotifier>(notifier);
    }

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => handler(request, cancellationToken);
    }
}

public sealed class M09WorkerBridgeIntegrationTests(M03AuthWebAppFixture fixture) : IClassFixture<M03AuthWebAppFixture>
{
    private const string InternalKey = "M09_Internal_Bridge_Test_Secret_Key_2026!";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task InternalInvalidateEndpoint_RejectsMissingInvalidAndJwtSubstitutedAuth()
    {
        await using var bridgeFactory = fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["InternalRealtime:InternalApiKey"] = InternalKey
        });
        using var client = bridgeFactory.CreateClient();

        var validPayload = new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.CommandStatusChanged,
            RealtimeConstants.Scopes.Zone,
            1,
            10,
            DateTime.UtcNow,
            Guid.NewGuid());

        // 1. Missing header -> 401.
        using (var resp = await client.PostAsJsonAsync("/internal/realtime/invalidate", validPayload))
        {
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // 2. Wrong header -> 401.
        using (var req = new HttpRequestMessage(HttpMethod.Post, "/internal/realtime/invalidate"))
        {
            req.Headers.Add(InternalRealtimeOptions.HeaderName, "wrong-secret");
            req.Content = JsonContent.Create(validPayload);
            using var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // 3. Valid JWT Bearer token WITHOUT internal key -> 401 (JWT must not substitute for internal key).
        var loginResp = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("vikram.kulkarni@example.com", M03AuthWebAppFixture.SeedPassword));
        loginResp.EnsureSuccessStatusCode();
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        using (var req = new HttpRequestMessage(HttpMethod.Post, "/internal/realtime/invalidate"))
        {
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
            req.Content = JsonContent.Create(validPayload);
            using var resp = await client.SendAsync(req);
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        // 4. Unconfigured InternalApiKey on server -> 401 even if header is sent.
        using var unconfiguredResp = await fixture.Client.SendAsync(new HttpRequestMessage(HttpMethod.Post, "/internal/realtime/invalidate")
        {
            Headers = { { InternalRealtimeOptions.HeaderName, InternalKey } },
            Content = JsonContent.Create(validPayload)
        });
        Assert.Equal(HttpStatusCode.Unauthorized, unconfiguredResp.StatusCode);
    }

    [Theory]
    [InlineData("UnknownEvent", "Zone", 1, 10L)]
    [InlineData("CommandStatusChanged", "BadScope", 1, 10L)]
    [InlineData("CommandStatusChanged", "Enterprise", 1, 10L)]
    [InlineData("CommandStatusChanged", "Zone", null, 10L)]
    [InlineData("CommandStatusChanged", "User", 0, 10L)]
    [InlineData("CommandStatusChanged", "Zone", 1, 0L)]
    public async Task InternalInvalidateEndpoint_RejectsMalformedOrInconsistentPayloads(
        string eventType,
        string scopeType,
        int? scopeId,
        long? entityId)
    {
        await using var bridgeFactory = fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["InternalRealtime:InternalApiKey"] = InternalKey
        });
        using var client = bridgeFactory.CreateClient();

        var payload = new RealtimeInvalidationEvent(
            eventType,
            scopeType,
            scopeId,
            entityId,
            DateTime.UtcNow,
            Guid.NewGuid());

        using var req = new HttpRequestMessage(HttpMethod.Post, "/internal/realtime/invalidate");
        req.Headers.Add(InternalRealtimeOptions.HeaderName, InternalKey);
        req.Content = JsonContent.Create(payload);

        using var resp = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.BadRequest, resp.StatusCode);
    }

    [Fact]
    public async Task InternalInvalidateEndpoint_ForwardsToSignalR_WithScopedAudienceIsolation()
    {
        await using var bridgeFactory = fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["InternalRealtime:InternalApiKey"] = InternalKey
        });
        using var client = bridgeFactory.CreateClient();

        var enterpriseLogin = await LoginAsync(client, "vikram.kulkarni@example.com");
        var zone1Login = await LoginAsync(client, "raghavendra.kamath@example.com"); // Zone 1
        var zone2Login = await LoginAsync(client, "meenakshi.bhat@example.com");     // Zone 2
        var consumer1Login = await LoginAsync(client, "ananya.shenoy@example.com");  // Consumer in Zone 1

        var enterpriseMessages = new ConcurrentQueue<SignalRInvalidationMessage>();
        var zone1Messages = new ConcurrentQueue<SignalRInvalidationMessage>();
        var zone2Messages = new ConcurrentQueue<SignalRInvalidationMessage>();
        var consumer1Messages = new ConcurrentQueue<SignalRInvalidationMessage>();

        await using var enterpriseHub = CreateHubConnection(bridgeFactory, client.BaseAddress!, enterpriseLogin.AccessToken);
        await using var zone1Hub = CreateHubConnection(bridgeFactory, client.BaseAddress!, zone1Login.AccessToken);
        await using var zone2Hub = CreateHubConnection(bridgeFactory, client.BaseAddress!, zone2Login.AccessToken);
        await using var consumer1Hub = CreateHubConnection(bridgeFactory, client.BaseAddress!, consumer1Login.AccessToken);

        enterpriseHub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => enterpriseMessages.Enqueue(m));
        zone1Hub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => zone1Messages.Enqueue(m));
        zone2Hub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => zone2Messages.Enqueue(m));
        consumer1Hub.On<SignalRInvalidationMessage>(RealtimeConstants.InvalidateClientMethod, m => consumer1Messages.Enqueue(m));

        await enterpriseHub.StartAsync();
        await zone1Hub.StartAsync();
        await zone2Hub.StartAsync();
        await consumer1Hub.StartAsync();

        // Allow LongPolling OnConnectedAsync group registration to settle on TestServer.
        await Task.Delay(250);

        // Use Worker's HttpRealtimeNotifier directly against the TestServer HTTP handler!
        using var bridgeHttpClient = bridgeFactory.CreateClient();
        var workerNotifier = new HttpRealtimeNotifier(
            bridgeHttpClient,
            Options.Create(new InternalRealtimeOptions
            {
                Enabled = true,
                ApiBaseUrl = bridgeHttpClient.BaseAddress!.ToString(),
                InternalApiKey = InternalKey,
                RequestTimeoutSeconds = 5
            }),
            NullLogger<HttpRealtimeNotifier>.Instance);

        await workerNotifier.PublishInvalidationAsync(new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.CommandStatusChanged,
            RealtimeConstants.Scopes.Zone,
            zone1Login.User.ZoneId!.Value,
            888,
            DateTime.UtcNow,
            Guid.NewGuid()));

        await workerNotifier.PublishInvalidationAsync(new RealtimeInvalidationEvent(
            RealtimeConstants.EventTypes.ReadingIngested,
            RealtimeConstants.Scopes.User,
            consumer1Login.User.UserId,
            999,
            DateTime.UtcNow,
            Guid.NewGuid()));

        var deadline = DateTime.UtcNow.AddSeconds(3);
        while (DateTime.UtcNow < deadline &&
               (enterpriseMessages.IsEmpty || zone1Messages.IsEmpty || consumer1Messages.IsEmpty))
        {
            await Task.Delay(25);
        }

        await Task.Delay(150);

        Assert.Single(enterpriseMessages);
        Assert.Equal("CommandStatusChanged", enterpriseMessages.First().EventType);
        Assert.Equal(888, enterpriseMessages.First().EntityId);

        Assert.Single(zone1Messages);
        Assert.Equal("CommandStatusChanged", zone1Messages.First().EventType);

        Assert.Empty(zone2Messages);

        Assert.Single(consumer1Messages);
        Assert.Equal("ReadingIngested", consumer1Messages.First().EventType);
        Assert.Equal(999, consumer1Messages.First().EntityId);
    }

    [Fact]
    public async Task ReadingIngestor_And_CommandHandler_PublishPostCommitOnly_AndIsolateNotifierFailures()
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var meter = await db.Meters.AsNoTracking().FirstAsync(m => m.Status == "Active");
        var throwingNotifier = new ThrowingRealtimeNotifier();
        var recordingNotifier = new RecordingRealtimeNotifier();

        // 1. Ingestor commits successfully even when notifier throws (failure isolation).
        var ingestorWithThrow = new MeterReadingIngestor(
            db,
            NullLogger<MeterReadingIngestor>.Instance,
            alertEvaluator: null,
            realtimeNotifier: throwingNotifier);

        var t1 = DateTime.UtcNow.AddMinutes(-10);
        var res1 = await ingestorWithThrow.IngestAsync(new IngestReadingCommand(
            meter.MeterId,
            t1,
            null,
            0.250000m,
            "SmartMeter"));
        Assert.True(res1.Accepted);

        // 2. Missing/invalid meter is rejected (no commit) -> notifier is NOT called.
        var ingestorWithRecord = new MeterReadingIngestor(
            db,
            NullLogger<MeterReadingIngestor>.Instance,
            alertEvaluator: null,
            realtimeNotifier: recordingNotifier);

        var invalidResult = await ingestorWithRecord.IngestAsync(new IngestReadingCommand(
            -999,
            t1,
            null,
            0.250000m,
            "SmartMeter"));
        Assert.False(invalidResult.Accepted);
        Assert.Empty(recordingNotifier.Events);

        // 3. Valid new reading commits -> emits both Meter (ZoneId) and User (OwnerUserId) ReadingIngested events.
        var t2 = t1.AddMinutes(1);
        var res2 = await ingestorWithRecord.IngestAsync(new IngestReadingCommand(
            meter.MeterId,
            t2,
            null,
            0.300000m,
            "SmartMeter"));
        Assert.True(res2.Accepted);
        Assert.Equal(2, recordingNotifier.Events.Count);
        Assert.Contains(recordingNotifier.Events, e =>
            e.EventType == RealtimeConstants.EventTypes.ReadingIngested &&
            e.ScopeType == RealtimeConstants.Scopes.Meter &&
            e.ScopeId == meter.ZoneId);
        Assert.Contains(recordingNotifier.Events, e =>
            e.EventType == RealtimeConstants.EventTypes.ReadingIngested &&
            e.ScopeType == RealtimeConstants.Scopes.User &&
            e.ScopeId == meter.OwnerUserId);

        // 4. Command handler: missing command does not publish.
        var cmdHandlerMissing = new MeterCommandMessageHandler(
            db,
            scope.ServiceProvider.GetRequiredService<IMeterPingSimulator>(),
            scope.ServiceProvider.GetRequiredService<IAuditWriter>(),
            TimeProvider.System,
            Options.Create(new WorkerOptions()),
            NullLogger<MeterCommandMessageHandler>.Instance,
            recordingNotifier);

        var missingOutcome = await cmdHandlerMissing.HandleAsync(new MeterCommandMessage(
            Guid.NewGuid().ToString("N"),
            MeterCommandMessage.CurrentSchemaVersion,
            Guid.NewGuid(),
            CommandId: 999_999_999,
            BatchRequestId: 999_999_999,
            MeterId: meter.MeterId,
            CommandType: "PingMeter",
            OccurredAtUtc: DateTime.UtcNow));

        Assert.Equal(CommandProcessingStatus.TerminalFailure, missingOutcome.Status);
        Assert.Equal(2, recordingNotifier.Events.Count); // Unchanged from step 3.
    }

    private static HubConnection CreateHubConnection(
        Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> factory,
        Uri baseAddress,
        string accessToken)
    {
        return new HubConnectionBuilder()
            .WithUrl(new Uri(baseAddress, $"/hubs/mdms?access_token={Uri.EscapeDataString(accessToken)}"), options =>
            {
                options.HttpMessageHandlerFactory = _ => factory.Server.CreateHandler();
                options.Transports = HttpTransportType.LongPolling;
            })
            .Build();
    }

    private static async Task<LoginResponse> LoginAsync(HttpClient client, string email)
    {
        var resp = await client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        resp.EnsureSuccessStatusCode();
        var payload = await resp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(payload);
        return payload!;
    }

    private sealed class ThrowingRealtimeNotifier : IRealtimeNotifier
    {
        public Task PublishInvalidationAsync(RealtimeInvalidationEvent invalidation, CancellationToken cancellationToken = default)
            => throw new HttpRequestException("Simulated bridge failure");
    }

    private sealed class RecordingRealtimeNotifier : IRealtimeNotifier
    {
        public List<RealtimeInvalidationEvent> Events { get; } = [];

        public Task PublishInvalidationAsync(RealtimeInvalidationEvent invalidation, CancellationToken cancellationToken = default)
        {
            Events.Add(invalidation);
            return Task.CompletedTask;
        }
    }
}
