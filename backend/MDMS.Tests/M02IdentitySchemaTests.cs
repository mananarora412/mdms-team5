using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MDMS.Tests;

public sealed class M02IdentitySchemaTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_m02_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;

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

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
        await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, "TestSeedPass@2026!");
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();

        var adminBuilder = new NpgsqlConnectionStringBuilder(_testConnectionString)
        {
            Database = "postgres"
        };

        await using var conn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await conn.OpenAsync();
        await using var terminateCmd = new NpgsqlCommand(
            $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{_testDatabaseName}' AND pid <> pg_backend_pid();",
            conn);
        await terminateCmd.ExecuteNonQueryAsync();

        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_testDatabaseName}\";", conn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task FreshMigrationAndSeed_PassesSeedValidator_WithUnifiedIdentityAndExtendedCoverage()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var result = await MdmsSeedValidator.ValidateAsync(dbContext);
        Assert.True(result.Passed, string.Join(Environment.NewLine, result.Failures));
    }

    [Fact]
    public async Task Seed_IsRepeatable_AndDoesNotResetPasswordsOrDuplicateData()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

        var adminBefore = await userManager.FindByEmailAsync("vikram.kulkarni@example.com");
        Assert.NotNull(adminBefore);
        var hashBefore = adminBefore!.PasswordHash;
        var userCountBefore = await dbContext.Users.CountAsync();
        var readingCountBefore = await dbContext.MeterReadings.CountAsync();

        var secondRunChanged = await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, "DifferentPass@2026!");
        Assert.False(secondRunChanged);

        var adminAfter = await userManager.FindByEmailAsync("vikram.kulkarni@example.com");
        Assert.NotNull(adminAfter);
        Assert.Equal(hashBefore, adminAfter!.PasswordHash);
        Assert.True(await userManager.CheckPasswordAsync(adminAfter, "TestSeedPass@2026!"));
        Assert.Equal(userCountBefore, await dbContext.Users.CountAsync());
        Assert.Equal(readingCountBefore, await dbContext.MeterReadings.CountAsync());
    }

    [Fact]
    public async Task Identity_PasswordVerification_AndSingleRoleInvariant_AreEnforced()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

        var consumer = await userManager.FindByEmailAsync("ananya.shenoy@example.com");
        Assert.NotNull(consumer);
        Assert.True(consumer!.Id > 0);
        Assert.True(await userManager.CheckPasswordAsync(consumer, "TestSeedPass@2026!"));
        Assert.False(await userManager.CheckPasswordAsync(consumer, "WrongPassword123!"));

        var roles = await userManager.GetRolesAsync(consumer);
        Assert.Single(roles);
        Assert.Equal(MdmsRoles.Consumer, roles[0]);

        // Database-level unique constraint on AspNetUserRoles.UserId prevents adding a second role directly
        var zoneAdminRole = await dbContext.Roles.SingleAsync(r => r.Name == MdmsRoles.ZoneAdmin);
        dbContext.UserRoles.Add(new IdentityUserRole<int> { UserId = consumer.Id, RoleId = zoneAdminRole.Id });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        dbContext.ChangeTracker.Clear();

        // SingleRoleAssignmentService replaces role atomically while preserving single-role invariant
        var tempUser = new User
        {
            FullName = "Role Switch Test",
            UserName = "roleswitch.test@example.com",
            Email = "roleswitch.test@example.com",
            Status = "Active",
            ZoneId = 1,
            CreatedAt = DateTime.UtcNow
        };
        var createRes = await userManager.CreateAsync(tempUser, "TestSeedPass@2026!");
        Assert.True(createRes.Succeeded);
        Assert.True((await roleService.SetSingleRoleAsync(tempUser, MdmsRoles.Consumer)).Succeeded);
        Assert.True((await roleService.SetSingleRoleAsync(tempUser, MdmsRoles.ZoneAdmin)).Succeeded);

        var updatedRoles = await userManager.GetRolesAsync(tempUser);
        Assert.Single(updatedRoles);
        Assert.Equal(MdmsRoles.ZoneAdmin, updatedRoles[0]);
    }

    [Fact]
    public async Task NormalizedEmail_Uniqueness_IsEnforcedAtDatabaseLevel()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        dbContext.Users.Add(new User
        {
            FullName = "Duplicate Normalized Email",
            UserName = "VIKRAM.KULKARNI@EXAMPLE.COM",
            NormalizedUserName = "VIKRAM.KULKARNI@EXAMPLE.COM",
            Email = "VIKRAM.KULKARNI@example.com",
            NormalizedEmail = "VIKRAM.KULKARNI@EXAMPLE.COM",
            Status = "Active",
            CreatedAt = DateTime.UtcNow
        });

        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public async Task SchemaConstraints_CoordinateAndLifecycleValidation_AreEnforced()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        // Invalid latitude (> 90)
        dbContext.Zones.Add(new Zone
        {
            ZoneName = "Invalid Coord Zone",
            Status = "Active",
            Latitude = 95.0m,
            Longitude = 74.8m
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
        dbContext.ChangeTracker.Clear();

        // Invalid lifecycle interval (EffectiveTo < EffectiveFrom)
        var user = await dbContext.Users.FirstAsync();
        dbContext.UserStatusHistories.Add(new UserStatusHistory
        {
            UserId = user.Id,
            Status = "Active",
            EffectiveFrom = new DateTime(2026, 6, 10, 0, 0, 0, DateTimeKind.Utc),
            EffectiveTo = new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc)
        });
        await Assert.ThrowsAsync<DbUpdateException>(() => dbContext.SaveChangesAsync());
    }

    [Fact]
    public async Task RoleDependentReadServices_WorkWithIdentityRoles_AndExposeNoIdentityInternals()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        var enterpriseAdminContext = new TestCurrentUserService(
            new CurrentUserContext(1, MdmsRoles.EnterpriseAdmin, null, "Active"));

        var userService = new UserReadService(dbContext, enterpriseAdminContext);
        var pagedZoneAdmins = await userService.GetPagedAsync(new UserPagedQuery { Role = MdmsRoles.ZoneAdmin, Page = 1, PageSize = 10 });
        Assert.Null(pagedZoneAdmins.NotFoundMessage);
        Assert.NotNull(pagedZoneAdmins.Value);
        Assert.Equal(4, pagedZoneAdmins.Value!.TotalCount);
        Assert.All(pagedZoneAdmins.Value.Items, item => Assert.Equal(MdmsRoles.ZoneAdmin, item.Role));

        var zoneService = new ZoneReadService(dbContext, enterpriseAdminContext);
        var zoneDetail = await zoneService.GetDetailsAsync(1);
        Assert.NotNull(zoneDetail);
        Assert.Equal(12, zoneDetail!.CustomerCount);

        var consumer = await dbContext.Users
            .FirstAsync(u => u.Email == "ananya.shenoy@example.com");
        var consumerContext = new TestCurrentUserService(
            new CurrentUserContext(consumer.Id, MdmsRoles.Consumer, consumer.ZoneId, consumer.Status));
        var dashboardService = new DashboardReadService(dbContext, consumerContext);
        var endUserDashboard = await dashboardService.GetEndUserDashboardAsync(consumer.Id);
        Assert.NotNull(endUserDashboard);
        Assert.Equal(consumer.Id, endUserDashboard!.UserId);

        var analyticsService = new AnalyticsReadService(dbContext, enterpriseAdminContext);
        var statusAnalytics = await analyticsService.GetUserStatusAnalyticsAsync(2026, MdmsRoles.Consumer);
        Assert.Equal(48, statusAnalytics.TotalUsers);

        var auditService = new AuditLogReadService(dbContext, enterpriseAdminContext);
        var auditPage = await auditService.GetPagedAsync(new AuditLogPagedQuery { Page = 1, PageSize = 5 });
        Assert.Null(auditPage.NotFoundMessage);
        Assert.NotNull(auditPage.Value);
        Assert.All(auditPage.Value!.Items, a => Assert.False(string.IsNullOrWhiteSpace(a.UserRole)));

        // Verify DTO types do not expose Identity security properties
        var userDtoProps = typeof(UserDto).GetProperties().Select(p => p.Name).ToHashSet();
        Assert.DoesNotContain(nameof(User.PasswordHash), userDtoProps);
        Assert.DoesNotContain(nameof(User.SecurityStamp), userDtoProps);
        Assert.DoesNotContain(nameof(User.ConcurrencyStamp), userDtoProps);
    }

    [Fact]
    public async Task ZoneCreate_ProvisionsDefaultZoneSetting_AndValidatorAllowsManualZoneWithFewerConsumers()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var auditWriter = scope.ServiceProvider.GetRequiredService<IAuditWriter>();
        var timeProvider = scope.ServiceProvider.GetRequiredService<TimeProvider>();

        var enterpriseAdmin = await dbContext.Users.FirstAsync(u => u.Email == "vikram.kulkarni@example.com");
        var adminContext = new TestCurrentUserService(
            new CurrentUserContext(enterpriseAdmin.Id, MdmsRoles.EnterpriseAdmin, null, "Active"));

        var zoneWriteService = new ZoneWriteService(
            dbContext,
            userManager,
            new NoOpAccountProvisioningService(),
            adminContext,
            auditWriter,
            timeProvider);

        var createResult = await zoneWriteService.CreateAsync(new CreateZoneRequest(
            ZoneName: "Puttur Manual Zone",
            Location: "Puttur, Dakshina Kannada",
            Pincode: "574201",
            Latitude: 12.759600m,
            Longitude: 75.202200m));

        Assert.True(createResult.Succeeded);
        Assert.NotNull(createResult.Value);
        var createdZoneId = createResult.Value!.Zone.ZoneId;

        var setting = await dbContext.ZoneSettings.SingleOrDefaultAsync(zs => zs.ZoneId == createdZoneId);
        Assert.NotNull(setting);
        Assert.Equal(ZoneSettingDefaults.HighConsumptionThreshold, setting!.HighConsumptionThreshold);
        Assert.Equal(ZoneSettingDefaults.LowConsumptionThreshold, setting.LowConsumptionThreshold);
        Assert.Equal(ZoneSettingDefaults.AbnormalReadingFrequency, setting.AbnormalReadingFrequency);
        Assert.Equal(ZoneSettingDefaults.InactiveMeterDuration, setting.InactiveMeterDuration);
        Assert.Equal(ZoneSettingDefaults.EmailNotifications, setting.EmailNotifications);
        Assert.Equal(ZoneSettingDefaults.SmsNotifications, setting.Smsnotifications);

        // Manually created zone with 0 consumers and no AdminUserId should pass MdmsSeedValidator
        var validation = await MdmsSeedValidator.ValidateAsync(dbContext);
        Assert.True(validation.Passed, string.Join(Environment.NewLine, validation.Failures));
    }

    [Fact]
    public async Task SeedBackfill_ProvisionsMissingZoneSettings_WithoutOverwritingCustomizedSettings()
    {
        using var scope = _serviceProvider.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

        // Customize Zone 1's existing settings
        var zone1Setting = await dbContext.ZoneSettings.SingleAsync(zs => zs.ZoneId == 1);
        zone1Setting.HighConsumptionThreshold = 42.50m;
        zone1Setting.Smsnotifications = true;

        // Add a legacy/manual zone without a ZoneSetting row
        var legacyZone = new Zone
        {
            ZoneName = "Legacy Missing Settings Zone",
            Status = "Active",
            Latitude = 12.800000m,
            Longitude = 74.900000m,
            CreatedAt = DateTime.UtcNow
        };
        dbContext.Zones.Add(legacyZone);
        await dbContext.SaveChangesAsync();

        var backfilled = await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, "TestSeedPass@2026!");
        Assert.True(backfilled);

        // Second pass should be a no-op
        var secondPass = await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, "TestSeedPass@2026!");
        Assert.False(secondPass);

        // Legacy zone now has default ZoneSettings
        var legacySetting = await dbContext.ZoneSettings.SingleOrDefaultAsync(zs => zs.ZoneId == legacyZone.ZoneId);
        Assert.NotNull(legacySetting);
        Assert.Equal(ZoneSettingDefaults.HighConsumptionThreshold, legacySetting!.HighConsumptionThreshold);

        // Customized Zone 1 settings were preserved
        var zone1SettingAfter = await dbContext.ZoneSettings.AsNoTracking().SingleAsync(zs => zs.ZoneId == 1);
        Assert.Equal(42.50m, zone1SettingAfter.HighConsumptionThreshold);
        Assert.True(zone1SettingAfter.Smsnotifications);
    }

    private static string ResolveBaseConnectionString()
    {
        var envConn = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(envConn))
        {
            return envConn;
        }

        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .Build();

        var secretConn = config.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(secretConn))
        {
            return secretConn;
        }

        throw new InvalidOperationException(
            "Unable to resolve PostgreSQL connection string for M02 integration tests. " +
            "Set ConnectionStrings__DefaultConnection or MDMS.API User Secrets.");
    }

    private sealed class TestCurrentUserService(CurrentUserContext context) : ICurrentUserService
    {
        public CurrentUserContext? CurrentUser => context;
        public bool IsAuthenticated => true;
        public CurrentUserContext GetRequiredUser() => context;
    }

    private sealed class NoOpAccountProvisioningService : IAccountProvisioningService
    {
        public Task<MutationResult<ProvisionedUserResult>> ProvisionUserAsync(
            ProvisionUserCommand command,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Not used in this test.");

        public Task<MutationResult<ProvisionedUserResult>> ResendSetupLinkAsync(
            int targetUserId,
            int actorUserId,
            string? clientApp = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Not used in this test.");

        public Task<(string DeliveryStatus, string? DeliveryMessage)> DispatchPendingSetupEmailAsync(
            int targetUserId,
            int actorUserId,
            string? clientApp = null,
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException("Not used in this test.");
    }
}
