using MDMS.Application.Billing;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MDMS.Tests;

public sealed class M06BillingAggregationIntegrationTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m06_1_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;

    private int _zoneId;
    private int _consumerId;
    private int _rollupMeterId;
    private int _subMinuteMeterId;
    private int _zeroUsageMeterId;
    private int _newMeterId;
    private int _establishedMissingMeterId;
    private int _deactivatedMeterId;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        _testConnectionString = builder.ConnectionString;

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _testConnectionString
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddInfrastructure(config);
        _serviceProvider = services.BuildServiceProvider();

        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await dbContext.Database.MigrateAsync();

        await SeedTestDataAsync(dbContext);
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public async Task TariffSnapshotProvider_ReadsEnterpriseSettings_AndPreservesInrWithoutConversion()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var provider = scope.ServiceProvider.GetRequiredService<ITariffSnapshotProvider>();

        var (slabSnapshot, slabCurrency, tzId) = await provider.GetActiveBillingContextAsync();
        Assert.Equal(TariffMode.Slab, slabSnapshot.Mode);
        Assert.Equal("INR", slabCurrency);
        Assert.Equal("Asia/Kolkata", tzId);
        Assert.Equal(3.50m, slabSnapshot.Slab1Rate);
        Assert.Equal(50.00m, slabSnapshot.FixedCharge);

        var setting = await dbContext.EnterpriseSettings.FirstAsync();
        setting.TariffMode = "Fixed";
        setting.FixedTariffRate = 6.40m;
        setting.Currency = "USD";
        await dbContext.SaveChangesAsync();

        var (fixedSnapshot, updatedCurrency, _) = await provider.GetActiveBillingContextAsync();
        Assert.Equal(TariffMode.Fixed, fixedSnapshot.Mode);
        Assert.Equal(6.40m, fixedSnapshot.FixedTariffRatePerKwh);
        Assert.Equal("USD", updatedCurrency);
        // Official slab rates remain INR-denominated without automatic FX conversion
        Assert.Equal(3.50m, fixedSnapshot.Slab1Rate);
    }

    [Fact]
    public async Task Aggregator_DeduplicatesRollups_PreservesSubMinutePrecision_AndEnforcesIstBoundaries()
    {
        using var scope = _serviceProvider.CreateScope();
        var aggregator = scope.ServiceProvider.GetRequiredService<IBillingConsumptionAggregator>();
        var calculator = scope.ServiceProvider.GetRequiredService<ITariffCalculator>();

        var november = new DateOnly(2026, 11, 1);
        var results = await aggregator.AggregateMetersMonthAsync(
            [_rollupMeterId, _subMinuteMeterId, _zeroUsageMeterId, _newMeterId, _establishedMissingMeterId, _deactivatedMeterId],
            november);

        // 1. Rollup + hourly deduplication + mixed live readings on Nov 1 & Nov 2 (partial month)
        var rollup = results[_rollupMeterId];
        Assert.Equal(ConsumptionCoverageStatus.Partial, rollup.CoverageStatus);
        Assert.True(rollup.HasUsableReadings);
        // Day 1: hourly 1.25 + 1.75 = 3.00 (daily rollup 99.00 on same day must be deduplicated!)
        // Day 2: daily rollup 4.50 (no hourly readings on Day 2)
        // Boundary reading at 2026-10-31T18:29:59Z (23:59:59 IST Oct 31) excluded; 2026-10-31T18:30:00Z (00:00:00 IST Nov 1) included!
        Assert.Equal(7.500000m, rollup.TotalConsumption);
        Assert.Equal(2, rollup.DaysWithReadings);
        Assert.Equal(30, rollup.TotalDaysInPeriod);
        Assert.Equal(3, rollup.TotalReadingsCount);

        // 2. Sub-minute multiple readings within same hour preserve 6-decimal precision
        var subMinute = results[_subMinuteMeterId];
        Assert.Equal(0.012345m, subMinute.TotalConsumption);
        Assert.Equal(3, subMinute.TotalReadingsCount);
        Assert.True(subMinute.HasUsableReadings);

        // 3. Valid zero consumption vs missing readings vs newly commissioned
        var zeroUsage = results[_zeroUsageMeterId];
        Assert.Equal(ConsumptionCoverageStatus.ValidZeroConsumption, zeroUsage.CoverageStatus);
        Assert.True(zeroUsage.HasUsableReadings);
        Assert.Equal(0m, zeroUsage.TotalConsumption);

        var newlyCommissioned = results[_newMeterId];
        Assert.Equal(ConsumptionCoverageStatus.NewlyCommissionedNoReadings, newlyCommissioned.CoverageStatus);
        Assert.False(newlyCommissioned.HasUsableReadings);

        var establishedMissing = results[_establishedMissingMeterId];
        Assert.Equal(ConsumptionCoverageStatus.NoUsableReadings, establishedMissing.CoverageStatus);
        Assert.False(establishedMissing.HasUsableReadings);

        // 4. Deactivated meter with valid historical consumption in the period
        var deactivated = results[_deactivatedMeterId];
        Assert.Equal("Deactivated", deactivated.MeterStatus);
        Assert.True(deactivated.HasUsableReadings);
        Assert.Equal(12.345678m, deactivated.TotalConsumption);

        // 5. End-to-end reconciliation: Aggregator -> TariffCalculator -> DailyCostAllocator
        var tariff = calculator.Calculate(deactivated.TotalConsumption, TariffCalculator.CreateOfficialSlabDefault());
        var allocation = DailyCostAllocator.Allocate(deactivated.DailyBreakdown, tariff, lateFee: 25.00m);
        Assert.Equal(tariff.TotalAmount, allocation.Days.Sum(d => d.Cost));
        Assert.Equal(tariff.TotalAmount + 25.00m, allocation.TotalWithLateFee);
    }

    private async Task SeedTestDataAsync(MdmsDbContext dbContext)
    {
        dbContext.EnterpriseSettings.Add(new EnterpriseSetting
        {
            TimeZone = "Asia/Kolkata",
            Currency = "INR",
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            DateFormat = "dd/MM/yyyy"
        });

        var zone = new Zone
        {
            ZoneName = "M06 Test Zone",
            Location = "Test Location",
            Pincode = "575001",
            Status = "Active"
        };
        dbContext.Zones.Add(zone);
        await dbContext.SaveChangesAsync();
        _zoneId = zone.ZoneId;

        var consumer = new User
        {
            UserName = "m06.consumer@test.local",
            NormalizedUserName = "M06.CONSUMER@TEST.LOCAL",
            Email = "m06.consumer@test.local",
            NormalizedEmail = "M06.CONSUMER@TEST.LOCAL",
            FullName = "M06 Consumer",
            Status = "Active",
            ZoneId = _zoneId,
            SecurityStamp = Guid.NewGuid().ToString("N")
        };
        dbContext.Users.Add(consumer);
        await dbContext.SaveChangesAsync();
        _consumerId = consumer.Id;

        var meters = new[]
        {
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M06-ROLLUP", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M06-SUBMIN", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M06-ZERO", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M06-NEW", Status = "Active", InstalledDate = new DateOnly(2026, 11, 20) },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M06-MISSING", Status = "Active", InstalledDate = new DateOnly(2026, 1, 1) },
            new Meter { OwnerUserId = _consumerId, ZoneId = _zoneId, MeterNumber = "M06-DEACT", Status = "Deactivated", InstalledDate = new DateOnly(2026, 1, 1) }
        };
        dbContext.Meters.AddRange(meters);
        await dbContext.SaveChangesAsync();

        _rollupMeterId = meters[0].MeterId;
        _subMinuteMeterId = meters[1].MeterId;
        _zeroUsageMeterId = meters[2].MeterId;
        _newMeterId = meters[3].MeterId;
        _establishedMissingMeterId = meters[4].MeterId;
        _deactivatedMeterId = meters[5].MeterId;

        dbContext.MeterReadings.AddRange(
            // Oct 31 23:59:59 IST (excluded from Nov)
            new MeterReading { MeterId = _rollupMeterId, ReadingTime = new DateTime(2026, 10, 31, 18, 29, 59, DateTimeKind.Utc), ReadingValue = 100.000000m, Consumption = 5.000000m, Source = "SmartMeter" },
            // Nov 1 00:00:00 IST (included in Nov)
            new MeterReading { MeterId = _rollupMeterId, ReadingTime = new DateTime(2026, 10, 31, 18, 30, 0, DateTimeKind.Utc), ReadingValue = 101.250000m, Consumption = 1.250000m, Source = "SmartMeter" },
            // Nov 1 10:00:00 IST
            new MeterReading { MeterId = _rollupMeterId, ReadingTime = new DateTime(2026, 11, 1, 4, 30, 0, DateTimeKind.Utc), ReadingValue = 103.000000m, Consumption = 1.750000m, Source = "SmartMeter" },
            // Duplicate daily rollup on Nov 1 (must be ignored by DeduplicateHourlyAndDailyRollups)
            new MeterReading { MeterId = _rollupMeterId, ReadingTime = new DateTime(2026, 11, 1, 23, 59, 0, DateTimeKind.Utc), ReadingValue = 202.000000m, Consumption = 99.000000m, Source = "SmartMeter", Notes = "Scheduled AMI daily rollup" },
            // Nov 2 daily rollup with no hourly readings on Nov 2 (must be kept!)
            new MeterReading { MeterId = _rollupMeterId, ReadingTime = new DateTime(2026, 11, 2, 23, 59, 0, DateTimeKind.Utc), ReadingValue = 107.500000m, Consumption = 4.500000m, Source = "SmartMeter", Notes = "Scheduled AMI daily rollup" },

            // Multiple sub-minute live readings within the same hour
            new MeterReading { MeterId = _subMinuteMeterId, ReadingTime = new DateTime(2026, 11, 10, 12, 0, 0, DateTimeKind.Utc), ReadingValue = 500.004115m, Consumption = 0.004115m, Source = "Simulated" },
            new MeterReading { MeterId = _subMinuteMeterId, ReadingTime = new DateTime(2026, 11, 10, 12, 0, 20, DateTimeKind.Utc), ReadingValue = 500.008230m, Consumption = 0.004115m, Source = "Simulated" },
            new MeterReading { MeterId = _subMinuteMeterId, ReadingTime = new DateTime(2026, 11, 10, 12, 0, 40, DateTimeKind.Utc), ReadingValue = 500.012345m, Consumption = 0.004115m, Source = "Simulated" },

            // Valid zero consumption
            new MeterReading { MeterId = _zeroUsageMeterId, ReadingTime = new DateTime(2026, 11, 15, 6, 0, 0, DateTimeKind.Utc), ReadingValue = 200.000000m, Consumption = 0.000000m, Source = "SmartMeter" },

            // Established meter with prior Oct reading, but zero readings in Nov
            new MeterReading { MeterId = _establishedMissingMeterId, ReadingTime = new DateTime(2026, 10, 15, 6, 0, 0, DateTimeKind.Utc), ReadingValue = 300.000000m, Consumption = 2.000000m, Source = "SmartMeter" },

            // Deactivated meter with valid Nov historical consumption
            new MeterReading { MeterId = _deactivatedMeterId, ReadingTime = new DateTime(2026, 11, 5, 6, 0, 0, DateTimeKind.Utc), ReadingValue = 412.345678m, Consumption = 12.345678m, Source = "SmartMeter" }
        );

        await dbContext.SaveChangesAsync();
    }

    private static string ResolveBaseConnectionString()
    {
        var env = Environment.GetEnvironmentVariable("MDMS_TEST_CONNECTION_STRING")
            ?? Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(env))
        {
            return env;
        }

        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .AddUserSecrets<M06BillingAggregationIntegrationTests>(optional: true)
            .Build();

        return config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No PostgreSQL connection string found for integration tests.");
    }

    private static async Task DropDatabaseIfExistsAsync(string connectionString, string databaseName)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            return;
        }

        try
        {
            var adminBuilder = new NpgsqlConnectionStringBuilder(connectionString)
            {
                Database = "postgres"
            };
            await using var conn = new NpgsqlConnection(adminBuilder.ConnectionString);
            await conn.OpenAsync();

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = $"""
                SELECT pg_terminate_backend(pid)
                FROM pg_stat_activity
                WHERE datname = '{databaseName}' AND pid <> pg_backend_pid();
                DROP DATABASE IF EXISTS "{databaseName}";
                """;
            await cmd.ExecuteNonQueryAsync();
        }
        catch
        {
            // Best-effort cleanup for isolated test database.
        }
    }
}
