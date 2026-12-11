using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Messaging;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Tests;

public sealed class M04BulkCommandsTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m04_test_{Guid.NewGuid():N}";
    private readonly string _exchangeName = $"mdms.m04.test.ex.{Guid.NewGuid():N}";
    private readonly string _queueName = $"mdms.m04.test.q.{Guid.NewGuid():N}";
    private readonly string _routingKey = $"m04.cmd.{Guid.NewGuid():N}";

    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;
    private TestCurrentUserService _currentUserService = null!;
    private FakeBulkCommandPublisher _fakePublisher = null!;
    private FakeMeterPingSimulator _fakePingSimulator = null!;
    private MutableTimeProvider _timeProvider = null!;

    private int _enterpriseUserId;
    private int _zone1AdminId;
    private int _zone2AdminId;
    private int _consumerUserId;
    private int _zone1ActiveMeter1Id;
    private int _zone1ActiveMeter2Id;
    private int _zone1ActiveNoReadingMeterId;
    private int _zone1DeactivatedMeterId;
    private int _zone2ActiveMeterId;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        _testConnectionString = builder.ConnectionString;

        await CreateTestDatabaseAsync(baseConnectionString, _testDatabaseName);

        _currentUserService = new TestCurrentUserService();
        _fakePublisher = new FakeBulkCommandPublisher();
        _fakePingSimulator = new FakeMeterPingSimulator();
        _timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 8, 15, 0, 0, TimeSpan.Zero));

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _testConnectionString,
                ["RabbitMq:HostName"] = Environment.GetEnvironmentVariable("RabbitMq__HostName") ?? "localhost",
                ["RabbitMq:Port"] = Environment.GetEnvironmentVariable("RabbitMq__Port") ?? "5672",
                ["RabbitMq:VirtualHost"] = Environment.GetEnvironmentVariable("RabbitMq__VirtualHost") ?? "/",
                ["RabbitMq:UserName"] = Environment.GetEnvironmentVariable("RabbitMq__UserName") ?? "guest",
                ["RabbitMq:Password"] = Environment.GetEnvironmentVariable("RabbitMq__Password") ?? "guest",
                ["RabbitMq:ExchangeName"] = _exchangeName,
                ["RabbitMq:QueueName"] = _queueName,
                ["RabbitMq:RoutingKey"] = _routingKey,
                ["Worker:MaxCommandAttempts"] = "3",
                ["Worker:StaleClaimTimeoutSeconds"] = "30",
                ["Worker:StaleQueuedThresholdSeconds"] = "20",
                ["Worker:PendingPublishGraceSeconds"] = "2",
                ["BulkCommands:MaxBatchSize"] = "5"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);

        services.RemoveAll<ICurrentUserService>();
        services.AddSingleton<ICurrentUserService>(_currentUserService);

        services.RemoveAll<IBulkCommandPublisher>();
        services.AddSingleton<IBulkCommandPublisher>(_fakePublisher);

        services.RemoveAll<IRealtimeNotifier>();
        services.AddSingleton<IRealtimeNotifier, NoopRealtimeNotifier>();

        services.RemoveAll<IMeterPingSimulator>();
        services.AddSingleton<IMeterPingSimulator>(_fakePingSimulator);

        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_timeProvider);

        _serviceProvider = services.BuildServiceProvider();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await dbContext.Database.MigrateAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
        await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, "TestSeedPass@2026!");

        var enterpriseUser = await dbContext.Users.AsNoTracking().SingleAsync(u => u.Email == "vikram.kulkarni@example.com");
        var zone1Admin = await dbContext.Users.AsNoTracking().SingleAsync(u => u.Email == "raghavendra.kamath@example.com");
        var zone2Admin = await dbContext.Users.AsNoTracking().SingleAsync(u => u.Email == "meenakshi.bhat@example.com");
        var consumer = await dbContext.Users.AsNoTracking().SingleAsync(u => u.Email == "ananya.shenoy@example.com");

        _enterpriseUserId = enterpriseUser.Id;
        _zone1AdminId = zone1Admin.Id;
        _zone2AdminId = zone2Admin.Id;
        _consumerUserId = consumer.Id;

        var zone1ActiveMeters = await dbContext.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == 1 && m.Status == "Active")
            .OrderBy(m => m.MeterId)
            .Take(2)
            .ToListAsync();
        _zone1ActiveMeter1Id = zone1ActiveMeters[0].MeterId;
        _zone1ActiveMeter2Id = zone1ActiveMeters[1].MeterId;

        _zone1DeactivatedMeterId = await dbContext.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == 1 && m.Status == "Deactivated")
            .Select(m => m.MeterId)
            .FirstAsync();

        _zone2ActiveMeterId = await dbContext.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == 2 && m.Status == "Active")
            .Select(m => m.MeterId)
            .FirstAsync();

        var noReadingMeter = new Meter
        {
            MeterNumber = "KA-MNG-NOREAD",
            OwnerUserId = consumer.Id,
            ZoneId = 1,
            Address = "Test Address No Reading",
            Status = "Active",
            InstalledDate = new DateOnly(2026, 12, 1),
            TariffCategory = "Residential",
            LastReading = null
        };
        dbContext.Meters.Add(noReadingMeter);
        await dbContext.SaveChangesAsync();
        _zone1ActiveNoReadingMeterId = noReadingMeter.MeterId;
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public async Task SubmitBulk_ValidationAndAuthorization_EnforcesAllRulesWithoutPartialWrites()
    {
        using var scope = _serviceProvider.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var initialBulkRequestCount = await dbContext.BulkCommandRequests.CountAsync();
        var initialMeterCommandCount = await dbContext.MeterCommands.CountAsync();

        // 1. Consumer denied
        SetCurrentUser(_consumerUserId, MdmsRoles.Consumer, 1);
        await Assert.ThrowsAsync<ForbiddenAccessException>(() =>
            service.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id])));

        // 2. Zone Admin cross-zone denied (writes rejected audit)
        SetCurrentUser(_zone1AdminId, MdmsRoles.ZoneAdmin, 1);
        var crossZoneResult = await service.SubmitBulkAsync(
            new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id, _zone2ActiveMeterId]));
        Assert.False(crossZoneResult.Succeeded);
        Assert.Equal(403, crossZoneResult.Error!.StatusCode);

        // 3. Invalid command type
        SetCurrentUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);
        var badType = await service.SubmitBulkAsync(new SubmitBulkCommandRequest("RebootMeter", [_zone1ActiveMeter1Id]));
        Assert.False(badType.Succeeded);
        Assert.Equal(400, badType.Error!.StatusCode);
        Assert.Equal("invalid_command_type", badType.Error.ErrorCode);

        // 4. Empty meter selection
        var emptyMeters = await service.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", []));
        Assert.False(emptyMeters.Succeeded);
        Assert.Equal("empty_meter_selection", emptyMeters.Error!.ErrorCode);

        // 5. Duplicate meter identifiers
        var dupMeters = await service.SubmitBulkAsync(
            new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id, _zone1ActiveMeter1Id]));
        Assert.False(dupMeters.Succeeded);
        Assert.Equal("duplicate_meter_ids", dupMeters.Error!.ErrorCode);

        // 6. Batch size limit exceeded (configured MaxBatchSize = 5)
        var tooMany = await service.SubmitBulkAsync(
            new SubmitBulkCommandRequest("PingMeter", [1, 2, 3, 4, 5, 6]));
        Assert.False(tooMany.Succeeded);
        Assert.Equal("batch_size_exceeded", tooMany.Error!.ErrorCode);

        // 7. Non-existent meter
        var missingMeter = await service.SubmitBulkAsync(
            new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id, 999999]));
        Assert.False(missingMeter.Succeeded);
        Assert.Equal("meters_not_found", missingMeter.Error!.ErrorCode);

        // 8. Ineligible (Deactivated) meter
        var inactiveMeter = await service.SubmitBulkAsync(
            new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id, _zone1DeactivatedMeterId]));
        Assert.False(inactiveMeter.Succeeded);
        Assert.Equal("ineligible_meters", inactiveMeter.Error!.ErrorCode);

        Assert.Equal(initialBulkRequestCount, await dbContext.BulkCommandRequests.CountAsync());
        Assert.Equal(initialMeterCommandCount, await dbContext.MeterCommands.CountAsync());
    }

    [Fact]
    public async Task SubmitBulk_IdempotencyKey_PreventsDuplicatesAndHandlesConcurrency()
    {
        SetCurrentUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);
        var key = $"idem-{Guid.NewGuid():N}";

        // Sequential idempotency
        using (var scope = _serviceProvider.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var first = await service.SubmitBulkAsync(
                new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id, _zone1ActiveMeter2Id], key));
            Assert.True(first.Succeeded);

            var second = await service.SubmitBulkAsync(
                new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter2Id, _zone1ActiveMeter1Id], key));
            Assert.True(second.Succeeded);
            Assert.Equal(first.Value!.RequestId, second.Value!.RequestId);

            // Different payload with same key -> 409 Conflict
            var conflict = await service.SubmitBulkAsync(
                new SubmitBulkCommandRequest("RequestLatestReading", [_zone1ActiveMeter1Id, _zone1ActiveMeter2Id], key));
            Assert.False(conflict.Succeeded);
            Assert.Equal(409, conflict.Error!.StatusCode);
        }

        // Concurrent idempotency
        var concurrentKey = $"idem-conc-{Guid.NewGuid():N}";
        var tasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var s = _serviceProvider.CreateAsyncScope();
            var svc = s.ServiceProvider.GetRequiredService<IMeterCommandService>();
            return await svc.SubmitBulkAsync(
                new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id], concurrentKey));
        });
        var results = await Task.WhenAll(tasks);

        Assert.All(results, r => Assert.True(r.Succeeded));
        var distinctRequestIds = results.Select(r => r.Value!.RequestId).Distinct().ToList();
        Assert.Single(distinctRequestIds);
    }

    [Fact]
    public async Task WorkerHandler_ExecutesPingAndLatestReading_WithoutCreatingNewReadings()
    {
        SetCurrentUser(_zone1AdminId, MdmsRoles.ZoneAdmin, 1);

        int initialReadingsCount;
        long pingRequestId;
        long readingRequestId;

        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            initialReadingsCount = await db.MeterReadings.CountAsync();

            var service = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var pingRes = await service.SubmitBulkAsync(
                new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id, _zone1ActiveMeter2Id]));
            Assert.True(pingRes.Succeeded);
            pingRequestId = pingRes.Value!.RequestId;

            var readingRes = await service.SubmitBulkAsync(
                new SubmitBulkCommandRequest("RequestLatestReading", [_zone1ActiveMeter1Id, _zone1ActiveNoReadingMeterId]));
            Assert.True(readingRes.Succeeded);
            readingRequestId = readingRes.Value!.RequestId;
        }

        // Process all published messages
        var publishedMessages = _fakePublisher.PublishedMessages.ToList();
        Assert.Equal(4, publishedMessages.Count);

        foreach (var msg in publishedMessages)
        {
            await using var scope = _serviceProvider.CreateAsyncScope();
            var handler = scope.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>();
            var outcome = await handler.HandleAsync(msg);
            if (msg.MeterId == _zone1ActiveNoReadingMeterId)
            {
                Assert.Equal(CommandProcessingStatus.TerminalFailure, outcome.Status);
            }
            else
            {
                Assert.Equal(CommandProcessingStatus.Succeeded, outcome.Status);
            }
        }

        await using (var verifyScope = _serviceProvider.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var service = verifyScope.ServiceProvider.GetRequiredService<IMeterCommandService>();

            // RequestLatestReading MUST NOT create new readings
            Assert.Equal(initialReadingsCount, await db.MeterReadings.CountAsync());

            var pingSummary = await service.GetRequestSummaryAsync(pingRequestId);
            Assert.NotNull(pingSummary.Value);
            Assert.Equal("Completed", pingSummary.Value.Status);
            Assert.Equal(2, pingSummary.Value.SucceededCount);
            Assert.Equal(0, pingSummary.Value.FailedCount);
            Assert.NotNull(pingSummary.Value.CompletedAtUtc);

            var readingSummary = await service.GetRequestSummaryAsync(readingRequestId);
            Assert.NotNull(readingSummary.Value);
            Assert.Equal("CompletedWithErrors", readingSummary.Value.Status);
            Assert.Equal(1, readingSummary.Value.SucceededCount);
            Assert.Equal(1, readingSummary.Value.FailedCount);

            var cmds = await service.GetPagedCommandsAsync(readingRequestId, new MeterCommandPagedQuery());
            Assert.NotNull(cmds.Value);
            var noReadingCmd = cmds.Value.Items.Single(c => c.MeterId == _zone1ActiveNoReadingMeterId);
            Assert.Equal("Failed", noReadingCmd.Status);
            Assert.Contains("No readings available", noReadingCmd.ErrorMessage);
            using (var payloadDoc = JsonDocument.Parse(noReadingCmd.ResultPayloadJson!))
            {
                Assert.False(payloadDoc.RootElement.GetProperty("hasReading").GetBoolean());
            }

            var okReadingCmd = cmds.Value.Items.Single(c => c.MeterId == _zone1ActiveMeter1Id);
            Assert.Equal("Succeeded", okReadingCmd.Status);
            using (var payloadDoc = JsonDocument.Parse(okReadingCmd.ResultPayloadJson!))
            {
                Assert.True(payloadDoc.RootElement.GetProperty("hasReading").GetBoolean());
            }
        }
    }

    [Fact]
    public async Task Reliability_ConcurrentClaim_DuplicateDelivery_AndLatePublishRace_AreSafe()
    {
        SetCurrentUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);

        // Simulate publish race: fake publisher delivers to Worker BEFORE API executes Pending->Queued update
        _fakePublisher.OnBeforeReturn = async msg =>
        {
            await using var workerScope = _serviceProvider.CreateAsyncScope();
            var handler = workerScope.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>();
            var outcome = await handler.HandleAsync(msg);
            Assert.Equal(CommandProcessingStatus.Succeeded, outcome.Status);
        };

        long requestId;
        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var res = await svc.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id]));
            Assert.True(res.Succeeded);
            requestId = res.Value!.RequestId;
        }

        _fakePublisher.OnBeforeReturn = null;
        var msg = _fakePublisher.PublishedMessages.Last();

        // Verify late Pending->Queued did NOT overwrite Succeeded
        await using (var checkScope = _serviceProvider.CreateAsyncScope())
        {
            var db = checkScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var cmd = await db.MeterCommands.AsNoTracking().SingleAsync(c => c.CommandId == msg.CommandId);
            Assert.Equal("Succeeded", cmd.Status);
            Assert.Equal(1, cmd.AttemptCount);
        }

        // Concurrent duplicate deliveries -> neither executes again, both ACK safely
        var dupTasks = Enumerable.Range(0, 3).Select(async _ =>
        {
            await using var s = _serviceProvider.CreateAsyncScope();
            var handler = s.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>();
            return await handler.HandleAsync(msg);
        });
        var dupOutcomes = await Task.WhenAll(dupTasks);
        Assert.All(dupOutcomes, o => Assert.Equal(CommandProcessingStatus.Succeeded, o.Status));

        // Concurrent claim on a fresh Queued command -> only 1 executes, others return Retryable
        long raceRequestId;
        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var res = await svc.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter2Id]));
            Assert.True(res.Succeeded);
            raceRequestId = res.Value!.RequestId;
        }

        var raceMsg = _fakePublisher.PublishedMessages.Last();
        var gate = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var executionCount = 0;
        _fakePingSimulator.CustomHandler = async (meterId, _, _, _, ct) =>
        {
            if (meterId == _zone1ActiveMeter2Id)
            {
                Interlocked.Increment(ref executionCount);
                await gate.Task.WaitAsync(ct);
            }
            return new PingSimulationResult(true, 33, false);
        };

        var t1 = Task.Run(async () =>
        {
            await using var s = _serviceProvider.CreateAsyncScope();
            return await s.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>().HandleAsync(raceMsg);
        });

        // Wait briefly for t1 to enter PingAsync, then fire t2
        await Task.Delay(150);
        var t2 = Task.Run(async () =>
        {
            await using var s = _serviceProvider.CreateAsyncScope();
            return await s.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>().HandleAsync(raceMsg);
        });

        var outcome2 = await t2;
        Assert.Equal(CommandProcessingStatus.RetryableFailure, outcome2.Status);

        gate.SetResult(true);
        var outcome1 = await t1;
        Assert.Equal(CommandProcessingStatus.Succeeded, outcome1.Status);
        Assert.Equal(1, executionCount);
        _fakePingSimulator.CustomHandler = null;
    }

    [Fact]
    public async Task Recovery_HandlesPublishFailures_StaleProcessing_AndRetryExhaustion()
    {
        SetCurrentUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);

        // Partial batch publication failure: 1st succeeds, 2nd fails
        var callCount = 0;
        _fakePublisher.ShouldFailPredicate = _ => Interlocked.Increment(ref callCount) == 2;

        long requestId;
        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var res = await svc.SubmitBulkAsync(
                new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id, _zone1ActiveMeter2Id]));
            Assert.True(res.Succeeded);
            Assert.Equal("InProgress", res.Value!.Status);
            requestId = res.Value.RequestId;
        }

        _fakePublisher.ShouldFailPredicate = null;

        await using (var dbScope = _serviceProvider.CreateAsyncScope())
        {
            var db = dbScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var cmds = await db.MeterCommands.OrderBy(c => c.CommandId).Where(c => c.RequestId == requestId).ToListAsync();
            Assert.Equal("Queued", cmds[0].Status);
            Assert.Equal("Pending", cmds[1].Status);

            // Simulate cmd[0] stuck in Processing with expired lease
            cmds[0].Status = "Processing";
            cmds[0].AttemptCount = 1;
            cmds[0].ClaimedAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-5);
            cmds[0].LeaseExpiresAtUtc = _timeProvider.GetUtcNow().UtcDateTime.AddMinutes(-3);
            await db.SaveChangesAsync();
        }

        // Advance time past PendingPublishGraceSeconds (2s) and run recovery
        _timeProvider.Advance(TimeSpan.FromSeconds(10));

        await using (var recScope = _serviceProvider.CreateAsyncScope())
        {
            var recovery = recScope.ServiceProvider.GetRequiredService<ICommandRecoveryService>();
            var recovered = await recovery.RecoverPendingAndStaleCommandsAsync();
            Assert.True(recovered >= 2);
        }

        // Verify both commands are now Queued and ready for Worker execution
        await using (var verifyScope = _serviceProvider.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var cmds = await db.MeterCommands.AsNoTracking().Where(c => c.RequestId == requestId).ToListAsync();
            Assert.All(cmds, c => Assert.Equal("Queued", c.Status));
        }

        // Now test retry exhaustion via transient failures
        _fakePingSimulator.CustomHandler = (_, _, _, _, _) =>
            Task.FromResult(new PingSimulationResult(false, 0, IsTransientFailure: true, "Simulated transient timeout"));

        var targetMsg = _fakePublisher.PublishedMessages.Last(m => m.BatchRequestId == requestId);
        for (var i = 0; i < 3; i++)
        {
            await using var s = _serviceProvider.CreateAsyncScope();
            var outcome = await s.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>().HandleAsync(targetMsg);
            if (i < 2)
            {
                Assert.Equal(CommandProcessingStatus.RetryableFailure, outcome.Status);
            }
            else
            {
                Assert.Equal(CommandProcessingStatus.TerminalFailure, outcome.Status);
            }
        }

        await using (var finalScope = _serviceProvider.CreateAsyncScope())
        {
            var db = finalScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var exhaustedCmd = await db.MeterCommands.AsNoTracking().SingleAsync(c => c.CommandId == targetMsg.CommandId);
            Assert.Equal("Failed", exhaustedCmd.Status);
            Assert.Equal(3, exhaustedCmd.AttemptCount);
            Assert.NotNull(exhaustedCmd.CompletedAtUtc);
        }

        _fakePingSimulator.CustomHandler = null;
    }

    [Fact]
    public async Task ScopeIsolation_ZoneAdminCannotAccessForeignHistory()
    {
        SetCurrentUser(_zone1AdminId, MdmsRoles.ZoneAdmin, 1);

        long zone1RequestId;
        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var res = await svc.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id]));
            Assert.True(res.Succeeded);
            zone1RequestId = res.Value!.RequestId;
        }

        // Switch to Zone 2 Admin
        SetCurrentUser(_zone2AdminId, MdmsRoles.ZoneAdmin, 2);
        await using (var z2Scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = z2Scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var paged = await svc.GetPagedRequestsAsync(new BulkCommandPagedQuery());
            Assert.Empty(paged.Value!.Items);

            var summary = await svc.GetRequestSummaryAsync(zone1RequestId);
            Assert.Null(summary.Value);

            var commands = await svc.GetPagedCommandsAsync(zone1RequestId, new MeterCommandPagedQuery());
            Assert.Null(commands.Value);
        }
    }

    [Fact]
    public async Task Recovery_BoundedPublishFailureExhaustion_AndNoDuplicateRepublish()
    {
        SetCurrentUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);
        _fakePublisher.ShouldFailPredicate = _ => true;

        long requestId;
        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var res = await svc.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id]));
            Assert.True(res.Succeeded);
            Assert.Equal("Pending", res.Value!.Status);
            requestId = res.Value.RequestId;
        }

        // MaxCommandAttempts = 3 -> 3 recovery publish failures exhaust retries and mark command Failed
        for (var i = 0; i < 4; i++)
        {
            _timeProvider.Advance(TimeSpan.FromSeconds(35));
            await using var recScope = _serviceProvider.CreateAsyncScope();
            var recovery = recScope.ServiceProvider.GetRequiredService<ICommandRecoveryService>();
            await recovery.RecoverPendingAndStaleCommandsAsync();
        }

        await using (var verifyScope = _serviceProvider.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var cmd = await db.MeterCommands.AsNoTracking().SingleAsync(c => c.RequestId == requestId);
            Assert.Equal("Failed", cmd.Status);
            Assert.Equal(3, cmd.AttemptCount);

            var batch = await db.BulkCommandRequests.AsNoTracking().SingleAsync(r => r.RequestId == requestId);
            Assert.Equal("Failed", batch.Status);
            Assert.NotNull(batch.CompletedAtUtc);
        }

        // Now verify no uncontrolled duplicate republish on healthy Queued commands
        _fakePublisher.ShouldFailPredicate = null;
        var countBefore = _fakePublisher.PublishedMessages.Count;
        await using (var scope2 = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope2.ServiceProvider.GetRequiredService<IMeterCommandService>();
            await svc.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter2Id]));
        }

        Assert.Equal(countBefore + 1, _fakePublisher.PublishedMessages.Count);

        // Running recovery immediately (before StaleQueuedThresholdSeconds) must NOT republish
        await using (var recScope = _serviceProvider.CreateAsyncScope())
        {
            var recovery = recScope.ServiceProvider.GetRequiredService<ICommandRecoveryService>();
            var recovered = await recovery.RecoverPendingAndStaleCommandsAsync();
            Assert.Equal(0, recovered);
        }

        Assert.Equal(countBefore + 1, _fakePublisher.PublishedMessages.Count);
    }

    [Fact]
    public async Task SupersededExpiredClaim_CannotOverwriteNewerWorkerResult()
    {
        SetCurrentUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);

        long requestId;
        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var res = await svc.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id]));
            Assert.True(res.Succeeded);
            requestId = res.Value!.RequestId;
        }

        var msg = _fakePublisher.PublishedMessages.Last(m => m.BatchRequestId == requestId);

        var workerAStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var allowWorkerAFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        _fakePingSimulator.CustomHandler = async (_, _, _, attemptNumber, ct) =>
        {
            if (attemptNumber == 1)
            {
                workerAStarted.TrySetResult(true);
                await allowWorkerAFinish.Task.WaitAsync(ct);
                return new PingSimulationResult(true, 99, false);
            }

            return new PingSimulationResult(true, 44, false);
        };

        // Worker A claims (AttemptCount = 1) and stalls inside PingAsync
        var workerATask = Task.Run(async () =>
        {
            await using var s = _serviceProvider.CreateAsyncScope();
            return await s.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>().HandleAsync(msg);
        });

        await workerAStarted.Task;

        // Expire Worker A's 30s lease, then Worker B reclaims (AttemptCount = 2) and completes with 44 ms
        _timeProvider.Advance(TimeSpan.FromSeconds(45));
        await using (var workerBScope = _serviceProvider.CreateAsyncScope())
        {
            var outcomeB = await workerBScope.ServiceProvider
                .GetRequiredService<IMeterCommandMessageHandler>()
                .HandleAsync(msg);
            Assert.Equal(CommandProcessingStatus.Succeeded, outcomeB.Status);
        }

        // Now Worker A wakes up and tries to persist 99 ms; conditional update must reject it
        allowWorkerAFinish.SetResult(true);
        await workerATask;
        _fakePingSimulator.CustomHandler = null;

        await using (var verifyScope = _serviceProvider.CreateAsyncScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var cmd = await db.MeterCommands.AsNoTracking().SingleAsync(c => c.CommandId == msg.CommandId);
            Assert.Equal("Succeeded", cmd.Status);
            Assert.Equal(2, cmd.AttemptCount);
            Assert.Equal("Reachable (44 ms)", cmd.ResultSummary);
        }
    }

    [Fact]
    public async Task ConcurrentMultiInstanceRecovery_ClaimsPendingCommandOnlyOnce()
    {
        SetCurrentUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);
        _fakePublisher.ShouldFailPredicate = _ => true;

        long requestId;
        await using (var scope = _serviceProvider.CreateAsyncScope())
        {
            var svc = scope.ServiceProvider.GetRequiredService<IMeterCommandService>();
            var res = await svc.SubmitBulkAsync(new SubmitBulkCommandRequest("PingMeter", [_zone1ActiveMeter1Id]));
            Assert.True(res.Succeeded);
            requestId = res.Value!.RequestId;
        }

        _fakePublisher.ShouldFailPredicate = null;
        _timeProvider.Advance(TimeSpan.FromSeconds(10));

        // Simulate 4 concurrent Worker instances running recovery on the same Pending command
        var recoveryTasks = Enumerable.Range(0, 4).Select(async _ =>
        {
            await using var recScope = _serviceProvider.CreateAsyncScope();
            return await recScope.ServiceProvider
                .GetRequiredService<ICommandRecoveryService>()
                .RecoverPendingAndStaleCommandsAsync();
        });

        var recoveredCounts = await Task.WhenAll(recoveryTasks);
        Assert.Equal(1, recoveredCounts.Sum());
        Assert.Single(_fakePublisher.PublishedMessages, m => m.BatchRequestId == requestId);
    }

    [Fact]
    public async Task EndToEnd_ApiToRabbitMqToWorkerToPostgres_CompletesBothCommandTypes()
    {
        var rabbitOptions = _serviceProvider.GetRequiredService<IOptions<RabbitMqOptions>>();
        await using var connManager = new RabbitMqConnectionManager(
            rabbitOptions,
            NullLogger<RabbitMqConnectionManager>.Instance,
            "mdms-m04-e2e-test");
        var topologyManager = new RabbitMqTopologyManager(
            rabbitOptions,
            NullLogger<RabbitMqTopologyManager>.Instance);

        await using var setupChannel = await connManager.CreateChannelAsync();
        await topologyManager.EnsureCommandTopologyAsync(setupChannel);

        await using var publisher = new RabbitMqBulkCommandPublisher(
            connManager,
            topologyManager,
            rabbitOptions,
            NullLogger<RabbitMqBulkCommandPublisher>.Instance);

        await using var consumer = new RabbitMqCommandConsumer(
            connManager,
            topologyManager,
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            rabbitOptions,
            NullLogger<RabbitMqCommandConsumer>.Instance);

        try
        {
            await consumer.StartAsync(retryNackDelayOverride: TimeSpan.FromMilliseconds(100));

            await using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
            {
                builder.UseEnvironment("Development");
                builder.UseSetting("ConnectionStrings:DefaultConnection", _testConnectionString);
                builder.UseSetting("Jwt:Issuer", "MDMS.API.Test");
                builder.UseSetting("Jwt:Audience", "MDMS.Clients.Test");
                builder.UseSetting("Jwt:SigningKey", "M04_E2E_Test_SigningKey_AtLeast32Chars_2026!");
                builder.UseSetting("Jwt:AccessTokenLifetimeMinutes", "60");
                builder.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
                builder.UseSetting("RabbitMq:ExchangeName", _exchangeName);
                builder.UseSetting("RabbitMq:QueueName", _queueName);
                builder.UseSetting("RabbitMq:RoutingKey", _routingKey);
                builder.UseSetting("RabbitMq:Password", rabbitOptions.Value.Password);

                builder.ConfigureServices(s =>
                {
                    s.RemoveAll<IBulkCommandPublisher>();
                    s.AddSingleton<IBulkCommandPublisher>(publisher);
                });
            });

            using var client = factory.CreateClient();

            // Login as Enterprise Admin
            var loginResp = await client.PostAsJsonAsync("/api/auth/login", new
            {
                email = "vikram.kulkarni@example.com",
                password = "TestSeedPass@2026!"
            });
            loginResp.EnsureSuccessStatusCode();
            var loginJson = await loginResp.Content.ReadFromJsonAsync<JsonElement>();
            var token = loginJson.GetProperty("accessToken").GetString()!;
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);

            // 1. E2E PingMeter
            var pingSubmit = await client.PostAsJsonAsync("/api/meter-commands/bulk", new
            {
                commandType = "PingMeter",
                meterIds = new[] { _zone1ActiveMeter1Id, _zone2ActiveMeterId },
                idempotencyKey = "e2e-ping-1"
            });
            Assert.Equal(HttpStatusCode.Accepted, pingSubmit.StatusCode);
            var pingSubmitted = await pingSubmit.Content.ReadFromJsonAsync<BulkCommandSubmissionResponse>();
            Assert.NotNull(pingSubmitted);

            var pingSummary = await PollUntilTerminalAsync(client, pingSubmitted!.RequestId);
            Assert.Equal("Completed", pingSummary.Status);
            Assert.Equal(2, pingSummary.SucceededCount);

            // 2. E2E RequestLatestReading (1 with readings, 1 without readings)
            var readSubmit = await client.PostAsJsonAsync("/api/meter-commands/bulk", new
            {
                commandType = "RequestLatestReading",
                meterIds = new[] { _zone1ActiveMeter1Id, _zone1ActiveNoReadingMeterId },
                idempotencyKey = "e2e-reading-1"
            });
            Assert.Equal(HttpStatusCode.Accepted, readSubmit.StatusCode);
            var readSubmitted = await readSubmit.Content.ReadFromJsonAsync<BulkCommandSubmissionResponse>();
            Assert.NotNull(readSubmitted);

            var readSummary = await PollUntilTerminalAsync(client, readSubmitted!.RequestId);
            Assert.Equal("CompletedWithErrors", readSummary.Status);
            Assert.Equal(1, readSummary.SucceededCount);
            Assert.Equal(1, readSummary.FailedCount);

            var pagedCommandsResp = await client.GetAsync($"/api/meter-commands/{readSubmitted.RequestId}/commands?page=1&pageSize=10");
            pagedCommandsResp.EnsureSuccessStatusCode();
            var pagedCommands = await pagedCommandsResp.Content.ReadFromJsonAsync<PagedResult<MeterCommandDto>>();
            Assert.NotNull(pagedCommands);
            Assert.Equal(2, pagedCommands!.TotalCount);
        }
        finally
        {
            await consumer.StopAsync();
            try
            {
                await setupChannel.QueueDeleteAsync(_queueName, ifUnused: false, ifEmpty: false);
                await setupChannel.ExchangeDeleteAsync(_exchangeName, ifUnused: false);
            }
            catch
            {
                // Best-effort test topology cleanup.
            }
        }
    }

    private static async Task<BulkCommandSummaryDto> PollUntilTerminalAsync(HttpClient client, long requestId)
    {
        for (var i = 0; i < 40; i++)
        {
            var resp = await client.GetAsync($"/api/meter-commands/{requestId}");
            resp.EnsureSuccessStatusCode();
            var summary = await resp.Content.ReadFromJsonAsync<BulkCommandSummaryDto>();
            if (summary is not null &&
                summary.Status is "Completed" or "CompletedWithErrors" or "Failed")
            {
                return summary;
            }

            await Task.Delay(150);
        }

        throw new TimeoutException($"Bulk command request {requestId} did not reach terminal state in time.");
    }

    private void SetCurrentUser(int userId, string role, int? zoneId)
    {
        _currentUserService.CurrentUser = new CurrentUserContext(
            UserId: userId,
            Role: role,
            ZoneId: zoneId,
            Status: "Active");
    }

    private static async Task DropDatabaseIfExistsAsync(string connString, string dbName)
    {
        var adminBuilder = new NpgsqlConnectionStringBuilder(connString) { Database = "postgres" };
        await using var conn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await conn.OpenAsync();
        await using var terminateCmd = new NpgsqlCommand(
            $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{dbName}' AND pid <> pg_backend_pid();",
            conn);
        await terminateCmd.ExecuteNonQueryAsync();
        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{dbName}\";", conn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    private static async Task CreateTestDatabaseAsync(string baseConnectionString, string dbName)
    {
        var adminBuilder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = "postgres",
            Pooling = false
        };
        await using var connection = new NpgsqlConnection(adminBuilder.ConnectionString);
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand($"CREATE DATABASE \"{dbName}\";", connection);
        await command.ExecuteNonQueryAsync();
    }

    private static string ResolveBaseConnectionString()
    {
        var envConn = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(envConn)) return envConn;

        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .Build();

        return config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("Unable to resolve PostgreSQL connection string.");
    }

    private sealed class TestCurrentUserService : ICurrentUserService
    {
        public CurrentUserContext? CurrentUser { get; set; }
        public bool IsAuthenticated => CurrentUser is not null;

        public CurrentUserContext GetRequiredUser() =>
            CurrentUser ?? throw new UnauthorizedAccessException("No authenticated user in test context.");
    }

    private sealed class NoopRealtimeNotifier : IRealtimeNotifier
    {
        public Task PublishInvalidationAsync(RealtimeInvalidationEvent invalidation, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private sealed class FakeBulkCommandPublisher : IBulkCommandPublisher
    {
        public ConcurrentQueue<MeterCommandMessage> PublishedMessages { get; } = new();
        public Func<MeterCommandMessage, bool>? ShouldFailPredicate { get; set; }
        public Func<MeterCommandMessage, Task>? OnBeforeReturn { get; set; }

        public async Task<bool> PublishAsync(MeterCommandMessage message, CancellationToken cancellationToken = default)
        {
            if (ShouldFailPredicate?.Invoke(message) == true)
            {
                return false;
            }

            PublishedMessages.Enqueue(message);
            if (OnBeforeReturn is not null)
            {
                await OnBeforeReturn(message);
            }

            return true;
        }
    }

    private sealed class FakeMeterPingSimulator : IMeterPingSimulator
    {
        public Func<int, string, string, int, CancellationToken, Task<PingSimulationResult>>? CustomHandler { get; set; }

        public Task<PingSimulationResult> PingAsync(
            int meterId,
            string meterNumber,
            string meterStatus,
            int attemptNumber,
            CancellationToken cancellationToken = default)
        {
            if (CustomHandler is not null)
            {
                return CustomHandler(meterId, meterNumber, meterStatus, attemptNumber, cancellationToken);
            }

            return Task.FromResult(new PingSimulationResult(true, 24, false));
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _current = initialUtc;
        public override DateTimeOffset GetUtcNow() => _current;
        public void Advance(TimeSpan delta) => _current = _current.Add(delta);
    }
}
