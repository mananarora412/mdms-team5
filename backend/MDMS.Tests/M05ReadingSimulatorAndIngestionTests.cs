using System.Collections.Concurrent;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using MDMS.Worker.HostedServices;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Tests;

public sealed class M05ReadingSimulatorAndIngestionTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m05_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;
    private MutableTimeProvider _timeProvider = null!;
    private QueueRandomSource _randomSource = null!;
    private SpyAlertEvaluator _alertEvaluator = null!;
    private TestCurrentUserService _currentUserService = null!;

    private int _enterpriseUserId;
    private int _zone1Id;
    private int _zone2Id;
    private int _zone1AdminId;
    private int _consumer1Id;
    private int _consumer2Id;
    private int _activeMeter1Id;
    private int _activeMeter2Id;
    private int _activeMeter3Id;
    private int _activeNoReadingMeterId;
    private int _commercialMeterId;
    private int _industrialMeterId;
    private int _deactivatedMeterId;
    private int _zone2ActiveMeterId;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        _testConnectionString = builder.ConnectionString;

        _timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 8, 12, 0, 0, TimeSpan.Zero));
        _randomSource = new QueueRandomSource();
        _alertEvaluator = new SpyAlertEvaluator();
        _currentUserService = new TestCurrentUserService();

        var config = BuildTestConfiguration(intervalSeconds: 20, maxMetersPerCycle: 3, enableSpikes: true, enableGaps: true);

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);

        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_timeProvider);

        services.RemoveAll<ISimulatorRandomSource>();
        services.AddSingleton<ISimulatorRandomSource>(_randomSource);

        services.RemoveAll<ICurrentUserService>();
        services.AddSingleton<ICurrentUserService>(_currentUserService);

        services.AddSingleton<IAlertEvaluator>(_alertEvaluator);

        _serviceProvider = services.BuildServiceProvider();

        await using var scope = _serviceProvider.CreateAsyncScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await dbContext.Database.MigrateAsync();

        await SeedTestWorldAsync(dbContext);
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();

        try
        {
            var baseBuilder = new NpgsqlConnectionStringBuilder(ResolveBaseConnectionString())
            {
                Database = "postgres"
            };
            await using var conn = new NpgsqlConnection(baseBuilder.ConnectionString);
            await conn.OpenAsync();
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT pg_terminate_backend(pid)
                FROM pg_stat_activity
                WHERE datname = '{_testDatabaseName}' AND pid <> pg_backend_pid();
                DROP DATABASE IF EXISTS "{_testDatabaseName}";
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
            // Best-effort cleanup of disposable test DB.
        }
    }

    [Fact]
    public void SimulatorOptions_Validation_EnforcesBounds()
    {
        var valid = new SimulatorOptions();
        Assert.True(SimulatorOptions.TryValidate(valid, out _));

        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { IntervalSeconds = 9 }, out _));
        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { IntervalSeconds = 31 }, out _));
        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { MaxMetersPerCycle = 0 }, out _));
        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { BatchSize = 101 }, out _));
        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { SpikeProbability = 1.5 }, out _));
        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { GapProbability = -0.1 }, out _));
        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { MaxElapsedGapSeconds = 5 }, out _));
        Assert.False(SimulatorOptions.TryValidate(new SimulatorOptions { MaxConcurrency = 0 }, out _));
    }

    [Fact]
    public async Task A01_HighConsumption_IsStrictlyAboveThresholdAndWatermarkMakesEvaluationIdempotent()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var setting = await db.ZoneSettings.SingleAsync(s => s.ZoneId == _zone1Id);
        setting.HighConsumptionThreshold = 25m;
        await db.SaveChangesAsync();

        db.MeterReadings.Add(new MeterReading
        {
            MeterId = _activeMeter1Id,
            ReadingTime = new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc),
            ReadingValue = 1275.125m,
            Consumption = 24.995m,
            Source = "A01Test"
        });
        await db.SaveChangesAsync();
        var equalThresholdReadingId = await db.MeterReadings
            .Where(r => r.MeterId == _activeMeter1Id)
            .MaxAsync(r => r.ReadingId);
        var evaluator = ActivatorUtilities.CreateInstance<AlertEvaluator>(scope.ServiceProvider);

        var atBoundary = await evaluator.EvaluateBatchAsync(new ReadingEvaluationBatch(
            _activeMeter1Id, _zone1Id, _consumer1Id, 0, equalThresholdReadingId,
            new DateTime(2026, 12, 8, 12, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(0, atBoundary);
        Assert.Empty(await db.Alerts.Where(a => a.MeterId == _activeMeter1Id).ToListAsync());

        db.MeterReadings.Add(new MeterReading
        {
            MeterId = _activeMeter1Id,
            ReadingTime = new DateTime(2026, 12, 8, 12, 0, 20, DateTimeKind.Utc),
            ReadingValue = 1275.125001m,
            Consumption = 0.000001m,
            Source = "A01Test"
        });
        await db.SaveChangesAsync();
        var crossedReadingId = await db.MeterReadings
            .Where(r => r.MeterId == _activeMeter1Id)
            .MaxAsync(r => r.ReadingId);

        var created = await evaluator.EvaluateBatchAsync(new ReadingEvaluationBatch(
            _activeMeter1Id, _zone1Id, _consumer1Id, equalThresholdReadingId, crossedReadingId,
            new DateTime(2026, 12, 8, 12, 0, 20, DateTimeKind.Utc)));
        var duplicate = await evaluator.EvaluateBatchAsync(new ReadingEvaluationBatch(
            _activeMeter1Id, _zone1Id, _consumer1Id, 0, crossedReadingId,
            new DateTime(2026, 12, 8, 12, 0, 20, DateTimeKind.Utc)));

        Assert.Equal(1, created);
        Assert.Equal(0, duplicate);
        var alert = await db.Alerts.SingleAsync(a => a.MeterId == _activeMeter1Id);
        Assert.Equal("HighConsumption", alert.RuleType);
        Assert.Equal("Open", alert.Status);
        Assert.True(alert.ObservedValue > alert.ThresholdValue);
        Assert.Equal(1, await db.BusinessEvents.CountAsync(e => e.EventType == "AlertCreated"));
    }

    [Fact]
    public async Task A01_AbnormalFrequency_UsesMeterCadenceAndStrictMultiplierBoundary()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var meter = await db.Meters.SingleAsync(m => m.MeterId == _activeMeter2Id);
        meter.ExpectedReportingIntervalSeconds = 3600;
        var setting = await db.ZoneSettings.SingleAsync(s => s.ZoneId == _zone1Id);
        setting.AbnormalReadingFrequency = 3;

        var start = new DateTime(2026, 12, 8, 11, 5, 0, DateTimeKind.Utc);
        for (var i = 0; i < 4; i++)
        {
            db.MeterReadings.Add(new MeterReading
            {
                MeterId = _activeMeter2Id,
                ReadingTime = start.AddMinutes(i * 10),
                ReadingValue = 2000m + i,
                Consumption = 1m,
                Source = "A01Test"
            });
        }

        await db.SaveChangesAsync();
        var lastReadingId = await db.MeterReadings
            .Where(r => r.MeterId == _activeMeter2Id)
            .MaxAsync(r => r.ReadingId);
        var evaluator = ActivatorUtilities.CreateInstance<AlertEvaluator>(scope.ServiceProvider);

        var created = await evaluator.EvaluateBatchAsync(new ReadingEvaluationBatch(
            _activeMeter2Id, _zone1Id, _consumer1Id, 0, lastReadingId, start.AddMinutes(30)));

        Assert.Equal(1, created);
        var alert = await db.Alerts.SingleAsync(a => a.MeterId == _activeMeter2Id);
        Assert.Equal("AbnormalFrequency", alert.RuleType);
        Assert.Equal(4m, alert.ObservedValue);
        Assert.Equal(3m, alert.ThresholdValue);
    }

    [Fact]
    public async Task A01_ScheduledRules_CreateCoveredLowDayAndInstalledNoReadingInactivityOnce()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var setting = await db.ZoneSettings.SingleAsync(s => s.ZoneId == _zone1Id);
        setting.LowConsumptionThreshold = 2m;
        setting.InactiveMeterDuration = 30;

        var lowMeter = await db.Meters.SingleAsync(m => m.MeterId == _activeMeter2Id);
        lowMeter.ExpectedReportingIntervalSeconds = 3600;
        lowMeter.InstalledDate = new DateOnly(2026, 1, 1);

        var dayStartUtc = new DateTime(2026, 12, 6, 18, 30, 0, DateTimeKind.Utc);
        for (var hour = 0; hour < 24; hour++)
        {
            db.MeterReadings.Add(new MeterReading
            {
                MeterId = _activeMeter2Id,
                ReadingTime = dayStartUtc.AddHours(hour),
                ReadingValue = 2000m + hour,
                Consumption = 0m,
                Source = "A01Test"
            });
        }

        db.MeterReadings.Add(new MeterReading
        {
            MeterId = _activeMeter2Id,
            ReadingTime = new DateTime(2026, 12, 8, 11, 59, 0, DateTimeKind.Utc),
            ReadingValue = 2024m,
            Consumption = 0m,
            Source = "A01Test"
        });

        var inactiveMeter = await db.Meters.SingleAsync(m => m.MeterId == _activeNoReadingMeterId);
        inactiveMeter.InstalledDate = new DateOnly(2026, 10, 1);
        await db.SaveChangesAsync();

        var evaluator = ActivatorUtilities.CreateInstance<AlertEvaluator>(scope.ServiceProvider);
        var created = await evaluator.EvaluateInactiveMetersAsync();
        var repeated = await evaluator.EvaluateInactiveMetersAsync();

        Assert.Equal(2, created);
        Assert.Equal(0, repeated);
        Assert.Contains(await db.Alerts.ToListAsync(), a => a.MeterId == _activeMeter2Id && a.RuleType == "LowConsumption");
        Assert.Contains(await db.Alerts.ToListAsync(), a => a.MeterId == _activeNoReadingMeterId && a.RuleType == "InactiveMeter");
        Assert.DoesNotContain(await db.Alerts.ToListAsync(), a => a.MeterId == _zone2ActiveMeterId && a.RuleType == "InactiveMeter");
    }

    [Fact]
    public async Task A01_LifecyclePersistsActorsNotesAuditAndDurableEvents()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var alert = new Alert
        {
            ZoneId = _zone1Id,
            MeterId = _activeMeter1Id,
            Title = "A01 lifecycle test",
            Severity = "Warning",
            Status = "Open",
            RuleType = "HighConsumption",
            CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
        };
        db.Alerts.Add(alert);
        await db.SaveChangesAsync();
        _currentUserService.SetUser(_zone1AdminId, MdmsRoles.ZoneAdmin, _zone1Id);
        var writer = scope.ServiceProvider.GetRequiredService<IAlertWriteService>();

        var acknowledged = await writer.UpdateStatusAsync(alert.AlertId, new UpdateAlertStatusRequest("Acknowledged"));
        var resolved = await writer.UpdateStatusAsync(alert.AlertId, new UpdateAlertStatusRequest("Resolved", "Meter checked"));
        var persisted = await db.Alerts.AsNoTracking().SingleAsync(a => a.AlertId == alert.AlertId);

        Assert.True(acknowledged.Succeeded);
        Assert.True(resolved.Succeeded);
        Assert.Equal(_zone1AdminId, persisted.AcknowledgedByUserId);
        Assert.NotNull(persisted.AcknowledgedAtUtc);
        Assert.Equal(_zone1AdminId, persisted.ResolvedByUserId);
        Assert.NotNull(persisted.ResolvedAtUtc);
        Assert.Equal("Meter checked", persisted.ResolutionNote);
        Assert.Equal(2, await db.BusinessEvents.CountAsync(e => e.EventType == "AlertLifecycleChanged"));
        Assert.Equal(2, await db.AuditLogs.CountAsync(a => a.Action == "Alert.StatusChange" && a.Status == "Success"));
    }

    [Fact]
    public async Task IngestAsync_ValidCumulativeReading_PreservesSubMinutePrecisionAndUpdatesMeter()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var ingestor = scope.ServiceProvider.GetRequiredService<IMeterReadingIngestor>();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var t1 = new DateTime(2026, 12, 8, 12, 0, 20, DateTimeKind.Utc);
        var result = await ingestor.IngestAsync(new IngestReadingCommand(
            MeterId: _activeMeter1Id,
            ReadingTimeUtc: t1,
            ReadingValue: 1250.132500m,
            IntervalConsumption: null,
            Source: "SmartMeter",
            Notes: "Simulated SmartMeter interval"));

        Assert.True(result.Accepted);
        Assert.False(result.DuplicateIgnored);
        Assert.NotNull(result.ReadingId);
        Assert.Equal(1250.132500m, result.ResultingReadingValue);
        Assert.Equal(0.007500m, result.IntervalConsumption);

        var meter = await db.Meters.AsNoTracking().SingleAsync(m => m.MeterId == _activeMeter1Id);
        Assert.Equal(1250.132500m, meter.LastReading);
    }

    [Fact]
    public async Task IngestAsync_FirstReading_DoesNotTreatRegisterValueAsConsumption()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var ingestor = scope.ServiceProvider.GetRequiredService<IMeterReadingIngestor>();

        var result = await ingestor.IngestAsync(new IngestReadingCommand(
            MeterId: _activeNoReadingMeterId,
            ReadingTimeUtc: new DateTime(2026, 12, 8, 12, 1, 0, DateTimeKind.Utc),
            ReadingValue: 1500.000000m,
            IntervalConsumption: null,
            Source: "SmartMeter"));

        Assert.True(result.Accepted);
        Assert.Equal(1500.000000m, result.ResultingReadingValue);
        Assert.Equal(0m, result.IntervalConsumption);
    }

    [Fact]
    public async Task IngestAsync_HandlesDuplicatesConflictsOutOfOrderDecreaseAndInactive()
    {
        await using var scope = _serviceProvider.CreateAsyncScope();
        var ingestor = scope.ServiceProvider.GetRequiredService<IMeterReadingIngestor>();

        var ts = new DateTime(2026, 12, 8, 12, 2, 0, DateTimeKind.Utc);
        var first = await ingestor.IngestAsync(new IngestReadingCommand(
            _activeMeter2Id, ts, 2000.010000m, 0.010000m, "SmartMeter"));
        Assert.True(first.Accepted);
        Assert.False(first.DuplicateIgnored);

        // Identical duplicate
        var dup = await ingestor.IngestAsync(new IngestReadingCommand(
            _activeMeter2Id, ts, 2000.010000m, 0.010000m, "SmartMeter"));
        Assert.True(dup.Accepted);
        Assert.True(dup.DuplicateIgnored);
        Assert.Equal(first.ReadingId, dup.ReadingId);

        // Conflicting duplicate
        var conflict = await ingestor.IngestAsync(new IngestReadingCommand(
            _activeMeter2Id, ts, 2000.050000m, null, "SmartMeter"));
        Assert.False(conflict.Accepted);
        Assert.Contains("Conflicting", conflict.RejectionReason, StringComparison.OrdinalIgnoreCase);

        // Out-of-order
        var outOfOrder = await ingestor.IngestAsync(new IngestReadingCommand(
            _activeMeter2Id, ts.AddSeconds(-30), 2000.005000m, null, "SmartMeter"));
        Assert.False(outOfOrder.Accepted);
        Assert.Contains("Out-of-order", outOfOrder.RejectionReason, StringComparison.OrdinalIgnoreCase);

        // Negative value
        var negative = await ingestor.IngestAsync(new IngestReadingCommand(
            _activeMeter2Id, ts.AddSeconds(20), -1m, null, "SmartMeter"));
        Assert.False(negative.Accepted);

        // Cumulative decrease without AllowReset
        var decrease = await ingestor.IngestAsync(new IngestReadingCommand(
            _activeMeter2Id, ts.AddSeconds(20), 1999.000000m, null, "SmartMeter", AllowReset: false));
        Assert.False(decrease.Accepted);
        Assert.Contains("decreased", decrease.RejectionReason, StringComparison.OrdinalIgnoreCase);

        // Inactive meter
        var inactive = await ingestor.IngestAsync(new IngestReadingCommand(
            _deactivatedMeterId, ts.AddSeconds(20), 100.000000m, null, "SmartMeter"));
        Assert.False(inactive.Accepted);
        Assert.Contains("not active", inactive.RejectionReason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task IngestAsync_ConcurrentSameMeter_SerializesWithPostgreSqlRowLock()
    {
        var baseTime = new DateTime(2026, 12, 8, 13, 0, 0, DateTimeKind.Utc);
        var tasks = Enumerable.Range(1, 5).Select(async i =>
        {
            await using var scope = _serviceProvider.CreateAsyncScope();
            var ingestor = scope.ServiceProvider.GetRequiredService<IMeterReadingIngestor>();
            return await ingestor.IngestAsync(new IngestReadingCommand(
                MeterId: _activeMeter3Id,
                ReadingTimeUtc: baseTime.AddSeconds(i * 20),
                ReadingValue: null,
                IntervalConsumption: 0.005000m,
                Source: "SmartMeter",
                Notes: $"Simulated concurrent #{i}"));
        }).ToArray();

        var results = await Task.WhenAll(tasks);

        // Because concurrent tasks acquire FOR UPDATE in arbitrary order, any task whose timestamp
        // arrives after a later timestamp is safely rejected as out-of-order rather than corrupting state;
        // at least 1 succeeds and Meter.LastReading always equals the latest committed reading.
        Assert.Contains(results, r => r.Accepted && !r.DuplicateIgnored);

        await using var verifyScope = _serviceProvider.CreateAsyncScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var meter = await db.Meters.AsNoTracking().SingleAsync(m => m.MeterId == _activeMeter3Id);
        var latest = await db.MeterReadings.AsNoTracking()
            .Where(r => r.MeterId == _activeMeter3Id)
            .OrderByDescending(r => r.ReadingTime)
            .ThenByDescending(r => r.ReadingId)
            .FirstAsync();

        Assert.Equal(latest.ReadingValue, meter.LastReading);
    }

    [Fact]
    public async Task IngestAsync_AlertEvaluatorFailure_DoesNotRollbackReadingOrAdvanceWatermark()
    {
        _alertEvaluator.ThrowOnEvaluate = true;

        await using var scope = _serviceProvider.CreateAsyncScope();
        var ingestor = scope.ServiceProvider.GetRequiredService<IMeterReadingIngestor>();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var result = await ingestor.IngestAsync(new IngestReadingCommand(
            MeterId: _activeMeter1Id,
            ReadingTimeUtc: new DateTime(2026, 12, 8, 12, 10, 0, DateTimeKind.Utc),
            ReadingValue: 1250.200000m,
            IntervalConsumption: null,
            Source: "SmartMeter"));

        Assert.True(result.Accepted);
        var meter = await db.Meters.AsNoTracking().SingleAsync(m => m.MeterId == _activeMeter1Id);
        Assert.Equal(1250.200000m, meter.LastReading);
        Assert.Null(meter.LastAlertEvaluatedReadingId);
    }

    [Fact]
    public async Task Simulator_RoundRobinBoundedSelection_SpikesGapsAndLongGapContinuity()
    {
        // Active meters: _activeMeter1Id, _activeMeter2Id, _activeMeter3Id, _activeNoReadingMeterId,
        // _commercialMeterId, _industrialMeterId, _zone2ActiveMeterId => 7 active meters.
        // Batch limit = 3 => cyclesPerRound = ceil(7/3) = 3 => expected cadence = 3 * 20 = 60s.
        _randomSource.DefaultValue = 0.5; // No spikes (0.5 >= 0.03), no gaps (0.5 >= 0.05)

        await using var scope1 = _serviceProvider.CreateAsyncScope();
        var sim1 = scope1.ServiceProvider.GetRequiredService<IReadingSimulatorService>();
        var r1 = await sim1.RunCycleAsync();

        Assert.Equal(7, r1.ActiveMeterCount);
        Assert.Equal(3, r1.SelectedCount);
        Assert.Equal(3, r1.IngestedCount);
        Assert.Equal(60, r1.EffectiveExpectedReportingIntervalSeconds);

        _timeProvider.Advance(TimeSpan.FromSeconds(20));
        await using var scope2 = _serviceProvider.CreateAsyncScope();
        var sim2 = scope2.ServiceProvider.GetRequiredService<IReadingSimulatorService>();
        var r2 = await sim2.RunCycleAsync();
        Assert.Equal(3, r2.IngestedCount);

        // Long gap test: advance 5 days; consumption must remain bounded by MaxElapsedGapSeconds (300s), not 120 hours!
        _timeProvider.Advance(TimeSpan.FromDays(5));
        await using var scope3 = _serviceProvider.CreateAsyncScope();
        var sim3 = scope3.ServiceProvider.GetRequiredService<IReadingSimulatorService>();
        var r3 = await sim3.RunCycleAsync();
        Assert.True(r3.IngestedCount > 0);

        var db = scope3.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var recentReadings = await db.MeterReadings.AsNoTracking()
            .Where(r => r.ReadingTime == _timeProvider.GetUtcNow().UtcDateTime)
            .ToListAsync();

        Assert.All(recentReadings, r => Assert.InRange(r.Consumption!.Value, 0.0001m, 5.0m));

        // Gap test: force GapProbability trigger
        _randomSource.Enqueue(0.01); // < GapProbability 0.05 -> skips first meter in batch
        _timeProvider.Advance(TimeSpan.FromSeconds(20));
        var r4 = await sim3.RunCycleAsync();
        Assert.True(r4.SkippedGapCount >= 1);
    }

    [Fact]
    public async Task AnalyticsAndDashboards_DeduplicateHistoricalRollups_PreserveLive2359Readings_AndScopeLastSynced()
    {
        // Seed historical daily rollup at 2026-12-07T23:59:00Z + hourly reading on 2026-12-07T10:00:00Z for meter 1
        await using (var setupScope = _serviceProvider.CreateAsyncScope())
        {
            var db = setupScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            db.MeterReadings.AddRange(
                new MeterReading
                {
                    MeterId = _activeMeter1Id,
                    ReadingTime = new DateTime(2026, 12, 7, 10, 0, 0, DateTimeKind.Utc),
                    ReadingValue = 1245.000000m,
                    Consumption = 4.000000m,
                    Source = "SmartMeter",
                    Notes = null
                },
                new MeterReading
                {
                    MeterId = _activeMeter1Id,
                    ReadingTime = new DateTime(2026, 12, 7, 23, 59, 0, DateTimeKind.Utc),
                    ReadingValue = 1250.125000m,
                    Consumption = 9.000000m,
                    Source = "SmartMeter",
                    Notes = "Scheduled AMI daily rollup"
                });
            await db.SaveChangesAsync();

            var ingestor = setupScope.ServiceProvider.GetRequiredService<IMeterReadingIngestor>();
            // Live reading at 23:59:00 UTC on 2026-12-08 must NOT be discarded as a daily rollup!
            var live2359 = await ingestor.IngestAsync(new IngestReadingCommand(
                _activeMeter1Id,
                new DateTime(2026, 12, 8, 23, 59, 0, DateTimeKind.Utc),
                1250.145000m,
                null,
                "SmartMeter",
                "Simulated SmartMeter interval (1.2 kW)"));
            Assert.True(live2359.Accepted);
        }

        // Enterprise dashboard
        _currentUserService.SetUser(_enterpriseUserId, MdmsRoles.EnterpriseAdmin, null);
        await using var entScope = _serviceProvider.CreateAsyncScope();
        var dashboardService = entScope.ServiceProvider.GetRequiredService<IDashboardReadService>();
        var entDto = await dashboardService.GetEnterpriseDashboardAsync();
        Assert.Equal(new DateTime(2026, 12, 8, 23, 59, 0, DateTimeKind.Utc), entDto.LastSyncedAtUtc);
        Assert.True(entDto.HasConsumptionData);

        // Zone 1 dashboard
        _currentUserService.SetUser(_zone1AdminId, MdmsRoles.ZoneAdmin, _zone1Id);
        await using var zoneScope = _serviceProvider.CreateAsyncScope();
        var zoneDashboardService = zoneScope.ServiceProvider.GetRequiredService<IDashboardReadService>();
        var zoneDto = await zoneDashboardService.GetZoneDashboardAsync(_zone1Id);
        Assert.NotNull(zoneDto);
        Assert.Equal(new DateTime(2026, 12, 8, 23, 59, 0, DateTimeKind.Utc), zoneDto!.LatestReadingAt);

        // AnalyticsReadService
        var analyticsService = zoneScope.ServiceProvider.GetRequiredService<IAnalyticsReadService>();
        var analytics = await analyticsService.GetConsumptionAnalyticsAsync("zone", _zone1Id, _activeMeter1Id, "week", "daily", null, null);
        Assert.NotNull(analytics);
        Assert.True(analytics!.HasData);
        // 4.00 (hourly Dec 7) + 0.005 (seed Dec 8) + 0.02 (live Dec 8 23:59) = 4.025 -> 4.03
        Assert.Equal(4.03m, analytics.TotalCurrentKwh);

        // Consumer 1 dashboard (scoped to own meters only)
        _currentUserService.SetUser(_consumer1Id, MdmsRoles.Consumer, _zone1Id);
        await using var consumerScope = _serviceProvider.CreateAsyncScope();
        var consumerDashboardService = consumerScope.ServiceProvider.GetRequiredService<IDashboardReadService>();
        var endUserDto = await consumerDashboardService.GetEndUserDashboardAsync(_consumer1Id);
        Assert.NotNull(endUserDto);
        Assert.Equal(new DateTime(2026, 12, 8, 23, 59, 0, DateTimeKind.Utc), endUserDto!.LastSyncedAt);
        // 4.00 (hourly Dec 7) + 0.005 (seed Dec 8) + 0.02 (live Dec 8 23:59) = 4.025 -> 4.03 (not +9 from deduped rollup!)
        Assert.Equal(4.03m, endUserDto.CurrentConsumptionKwh);

        // Consumer 2 has no readings on its meter -> LastSyncedAt is null (not leaked from Consumer 1)
        _currentUserService.SetUser(_consumer2Id, MdmsRoles.Consumer, _zone2Id);
        await using var consumer2Scope = _serviceProvider.CreateAsyncScope();
        var consumer2Dashboard = consumer2Scope.ServiceProvider.GetRequiredService<IDashboardReadService>();
        var c2Dto = await consumer2Dashboard.GetEndUserDashboardAsync(_consumer2Id);
        Assert.NotNull(c2Dto);
        Assert.Null(c2Dto!.LastSyncedAt);
    }

    [Fact]
    public async Task HostedService_DisabledOrCancelled_StopsGracefully()
    {
        var disabledOptions = Options.Create(new SimulatorOptions { Enabled = false });
        var hostedDisabled = new ReadingSimulatorHostedService(
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            disabledOptions,
            NullLogger<ReadingSimulatorHostedService>.Instance);

        await hostedDisabled.StartAsync(CancellationToken.None);
        await hostedDisabled.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task WorkerHostedService_RunsMultipleRealCycles_ShutsDownGracefully_AndM04RetrievesLatestSimulatedReading()
    {
        _randomSource.DefaultValue = 0.5;
        // Advance time ahead of seeded readings so real PeriodicTimer cycles have positive elapsed intervals.
        _timeProvider.Advance(TimeSpan.FromSeconds(10));

        var enabledOptions = Options.Create(new SimulatorOptions
        {
            Enabled = true,
            IntervalSeconds = 10,
            MaxMetersPerCycle = 3,
            BatchSize = 3,
            MeterSelectionStrategy = MeterSelectionStrategy.RoundRobin,
            EnableSpikes = false,
            EnableGaps = false
        });

        var hostedService = new ReadingSimulatorHostedService(
            _serviceProvider.GetRequiredService<IServiceScopeFactory>(),
            enabledOptions,
            NullLogger<ReadingSimulatorHostedService>.Instance);

        await hostedService.StartAsync(CancellationToken.None);
        // Wait for startup cycle + 10s PeriodicTimer cycle; advance MutableTimeProvider before tick 2.
        await Task.Delay(TimeSpan.FromSeconds(2));
        _timeProvider.Advance(TimeSpan.FromSeconds(10));

        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            await using var pollScope = _serviceProvider.CreateAsyncScope();
            var pollDb = pollScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var count = await pollDb.MeterReadings.AsNoTracking()
                .CountAsync(r => r.Notes != null && r.Notes.StartsWith("Simulated"));
            if (count >= 6)
            {
                break;
            }

            await Task.Delay(250);
        }

        await hostedService.StopAsync(CancellationToken.None);

        await using var scope = _serviceProvider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var simulatedReadings = await db.MeterReadings.AsNoTracking()
            .Where(r => r.Notes != null && r.Notes.StartsWith("Simulated"))
            .OrderBy(r => r.ReadingId)
            .ToListAsync();

        Assert.True(simulatedReadings.Count >= 6, $"Expected at least 6 simulated readings across 2 cycles, got {simulatedReadings.Count}.");

        // Verify M04 RequestLatestReading retrieves the newly simulated reading from PostgreSQL.
        var targetMeterId = simulatedReadings[^1].MeterId;
        var expectedLatest = simulatedReadings.Where(r => r.MeterId == targetMeterId).OrderByDescending(r => r.ReadingTime).First();

        var batch = new BulkCommandRequest
        {
            CorrelationId = Guid.NewGuid(),
            RequestedByUserId = _enterpriseUserId,
            RequestedByRole = MdmsRoles.EnterpriseAdmin,
            CommandType = nameof(MeterCommandType.RequestLatestReading),
            TotalCount = 1,
            Status = "Pending",
            CreatedAtUtc = DateTime.UtcNow
        };
        db.BulkCommandRequests.Add(batch);
        await db.SaveChangesAsync();

        var cmd = new MeterCommand
        {
            RequestId = batch.RequestId,
            MeterId = targetMeterId,
            CommandType = nameof(MeterCommandType.RequestLatestReading),
            Status = nameof(MeterCommandStatus.Queued),
            AttemptCount = 0
        };
        db.MeterCommands.Add(cmd);
        await db.SaveChangesAsync();

        var handler = scope.ServiceProvider.GetRequiredService<IMeterCommandMessageHandler>();
        var outcome = await handler.HandleAsync(new MeterCommandMessage(
            MessageId: Guid.NewGuid().ToString("N"),
            SchemaVersion: MeterCommandMessage.CurrentSchemaVersion,
            CorrelationId: batch.CorrelationId,
            CommandId: cmd.CommandId,
            BatchRequestId: batch.RequestId,
            MeterId: targetMeterId,
            CommandType: nameof(MeterCommandType.RequestLatestReading),
            OccurredAtUtc: DateTime.UtcNow));

        Assert.Equal(CommandProcessingStatus.Succeeded, outcome.Status);

        var updatedCmd = await db.MeterCommands.AsNoTracking().SingleAsync(c => c.CommandId == cmd.CommandId);
        Assert.Equal(nameof(MeterCommandStatus.Succeeded), updatedCmd.Status);
        Assert.Contains(expectedLatest.ReadingValue.ToString("0.######"), updatedCmd.ResultSummary);
    }

    private IConfiguration BuildTestConfiguration(int intervalSeconds, int maxMetersPerCycle, bool enableSpikes, bool enableGaps)
    {
        return new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _testConnectionString,
                ["Simulator:Enabled"] = "false",
                ["Simulator:IntervalSeconds"] = intervalSeconds.ToString(),
                ["Simulator:MaxMetersPerCycle"] = maxMetersPerCycle.ToString(),
                ["Simulator:BatchSize"] = maxMetersPerCycle.ToString(),
                ["Simulator:EnableSpikes"] = enableSpikes.ToString(),
                ["Simulator:EnableGaps"] = enableGaps.ToString()
            })
            .Build();
    }

    private async Task SeedTestWorldAsync(MdmsDbContext db)
    {
        var z1 = new Zone { ZoneName = "Mangalore", Status = "Active" };
        var z2 = new Zone { ZoneName = "Udupi", Status = "Active" };
        db.Zones.AddRange(z1, z2);
        await db.SaveChangesAsync();
        _zone1Id = z1.ZoneId;
        _zone2Id = z2.ZoneId;

        db.ZoneSettings.AddRange(
            ZoneSettingDefaults.CreateDefault(z1.ZoneId),
            ZoneSettingDefaults.CreateDefault(z2.ZoneId));

        db.EnterpriseSettings.Add(new EnterpriseSetting
        {
            TimeZone = "Asia/Kolkata",
            Currency = "INR",
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            DateFormat = "dd/MM/yyyy"
        });

        var ent = new User { UserName = "ent@test.local", Email = "ent@test.local", FullName = "Ent Admin", Status = "Active" };
        var za1 = new User { UserName = "za1@test.local", Email = "za1@test.local", FullName = "Zone1 Admin", Status = "Active", ZoneId = z1.ZoneId };
        var c1 = new User { UserName = "c1@test.local", Email = "c1@test.local", FullName = "Consumer 1", Status = "Active", ZoneId = z1.ZoneId };
        var c2 = new User { UserName = "c2@test.local", Email = "c2@test.local", FullName = "Consumer 2", Status = "Active", ZoneId = z2.ZoneId };
        db.Users.AddRange(ent, za1, c1, c2);
        await db.SaveChangesAsync();

        _enterpriseUserId = ent.Id;
        _zone1AdminId = za1.Id;
        _consumer1Id = c1.Id;
        _consumer2Id = c2.Id;

        var entRole = await db.Roles.SingleAsync(r => r.Name == MdmsRoles.EnterpriseAdmin);
        var zaRole = await db.Roles.SingleAsync(r => r.Name == MdmsRoles.ZoneAdmin);
        var cRole = await db.Roles.SingleAsync(r => r.Name == MdmsRoles.Consumer);

        db.UserRoles.AddRange(
            new IdentityUserRole<int> { UserId = ent.Id, RoleId = entRole.Id },
            new IdentityUserRole<int> { UserId = za1.Id, RoleId = zaRole.Id },
            new IdentityUserRole<int> { UserId = c1.Id, RoleId = cRole.Id },
            new IdentityUserRole<int> { UserId = c2.Id, RoleId = cRole.Id });
        await db.SaveChangesAsync();

        var m1 = new Meter { MeterNumber = "M-101", OwnerUserId = c1.Id, ZoneId = z1.ZoneId, Status = "Active", TariffCategory = "Domestic", LastReading = 1250.125000m };
        var m2 = new Meter { MeterNumber = "M-102", OwnerUserId = c1.Id, ZoneId = z1.ZoneId, Status = "Active", TariffCategory = "Domestic", LastReading = 2000.000000m };
        var m3 = new Meter { MeterNumber = "M-103", OwnerUserId = c1.Id, ZoneId = z1.ZoneId, Status = "Active", TariffCategory = "Domestic", LastReading = 3000.000000m };
        var m4 = new Meter { MeterNumber = "M-104", OwnerUserId = c1.Id, ZoneId = z1.ZoneId, Status = "Active", TariffCategory = "Domestic", LastReading = null };
        var m5 = new Meter { MeterNumber = "M-105", OwnerUserId = c1.Id, ZoneId = z1.ZoneId, Status = "Active", TariffCategory = "Commercial", LastReading = 4000.000000m };
        var m6 = new Meter { MeterNumber = "M-106", OwnerUserId = c1.Id, ZoneId = z1.ZoneId, Status = "Active", TariffCategory = "Industrial", LastReading = 5000.000000m };
        var mInactive = new Meter { MeterNumber = "M-107", OwnerUserId = c1.Id, ZoneId = z1.ZoneId, Status = "Deactivated", TariffCategory = "Domestic", LastReading = 100.000000m };
        var mZone2 = new Meter { MeterNumber = "M-201", OwnerUserId = c2.Id, ZoneId = z2.ZoneId, Status = "Active", TariffCategory = "Domestic", LastReading = null };

        db.Meters.AddRange(m1, m2, m3, m4, m5, m6, mInactive, mZone2);
        await db.SaveChangesAsync();

        _activeMeter1Id = m1.MeterId;
        _activeMeter2Id = m2.MeterId;
        _activeMeter3Id = m3.MeterId;
        _activeNoReadingMeterId = m4.MeterId;
        _commercialMeterId = m5.MeterId;
        _industrialMeterId = m6.MeterId;
        _deactivatedMeterId = mInactive.MeterId;
        _zone2ActiveMeterId = mZone2.MeterId;

        db.MeterReadings.Add(new MeterReading
        {
            MeterId = m1.MeterId,
            ReadingTime = new DateTime(2026, 12, 8, 11, 59, 40, DateTimeKind.Utc),
            ReadingValue = 1250.125000m,
            Consumption = 0.005000m,
            Source = "SmartMeter"
        });
        await db.SaveChangesAsync();
    }

    private static string ResolveBaseConnectionString()
    {
        var env = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env;
        }

        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .Build();

        return config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No PostgreSQL connection string found for integration tests.");
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class QueueRandomSource : ISimulatorRandomSource
    {
        private readonly ConcurrentQueue<double> _queue = new();
        public double DefaultValue { get; set; } = 0.5;
        public void Enqueue(double value) => _queue.Enqueue(value);
        public double NextDouble() => _queue.TryDequeue(out var v) ? v : DefaultValue;
    }

    private sealed class SpyAlertEvaluator : IAlertEvaluator
    {
        public bool ThrowOnEvaluate { get; set; }
        public List<ReadingEvaluationBatch> EvaluatedBatches { get; } = [];

        public Task<int> EvaluateBatchAsync(ReadingEvaluationBatch batch, CancellationToken cancellationToken = default)
        {
            if (ThrowOnEvaluate)
            {
                throw new InvalidOperationException("Simulated A01 alert evaluation failure.");
            }

            EvaluatedBatches.Add(batch);
            return Task.FromResult(0);
        }

        public Task<int> EvaluateInactiveMetersAsync(CancellationToken cancellationToken = default) => Task.FromResult(0);
    }

    private sealed class TestCurrentUserService : ICurrentUserService
    {
        public CurrentUserContext? CurrentUser { get; private set; }
        public bool IsAuthenticated => CurrentUser is not null;

        public void SetUser(int userId, string role, int? zoneId) =>
            CurrentUser = new CurrentUserContext(userId, role, zoneId, "Active");

        public CurrentUserContext GetRequiredUser() =>
            CurrentUser ?? throw new UnauthorizedAccessException();
    }
}
