using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using MDMS.Application.Interfaces;
using MDMS.Application.DTOs;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MDMS.Tests;

public sealed class A02RetentionIntegrationTests(M10WebAppFixture fixture)
    : IClassFixture<M10WebAppFixture>
{
    [Fact]
    public async Task ManualAndScheduledRunsShareThePostgresOverlapLock()
    {
        await using var lockScope = fixture.Factory.Services.CreateAsyncScope();
        var lockDb = lockScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await using var transaction = await lockDb.Database.BeginTransactionAsync();
        var acquired = await lockDb.Database
            .SqlQueryRaw<bool>("SELECT pg_try_advisory_xact_lock(5521701849022813268) AS \"Value\"")
            .SingleAsync();
        Assert.True(acquired);

        using var runScope = fixture.Factory.Services.CreateScope();
        var service = runScope.ServiceProvider.GetRequiredService<IRetentionService>();
        await Assert.ThrowsAsync<RetentionExecutionInProgressException>(() => service.RunAsync(dryRun: true, actorUserId: null));
    }

    [Fact]
    public async Task ManualEndpointAllowsEnterprisePreviewAndRejectsZoneAdmin()
    {
        var enterpriseToken = await LoginAsRoleAsync(MdmsRoles.EnterpriseAdmin);
        using var enterpriseRequest = CreatePreviewRequest(enterpriseToken);
        using var enterpriseResponse = await fixture.Client.SendAsync(enterpriseRequest);
        Assert.Equal(HttpStatusCode.OK, enterpriseResponse.StatusCode);
        var preview = await enterpriseResponse.Content.ReadFromJsonAsync<RetentionRunResultDto>();
        Assert.NotNull(preview);
        Assert.True(preview.DryRun);

        var zoneToken = await LoginAsRoleAsync(MdmsRoles.ZoneAdmin);
        using var zoneRequest = CreatePreviewRequest(zoneToken);
        using var zoneResponse = await fixture.Client.SendAsync(zoneRequest);
        Assert.Equal(HttpStatusCode.Forbidden, zoneResponse.StatusCode);
    }

    [Fact]
    public async Task DryRunIsReadOnly_ActualRunPreservesUnbilledAndLatestReadings_AndIsRerunnable()
    {
        long billedReadingOneId;
        long billedReadingTwoId;
        long unbilledReadingId;
        long latestReadingId;
        long oldAuditLogId;
        int actorUserId;
        DateTime? previousRunAt;
        string previousSummary;

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var setting = await db.EnterpriseSettings.OrderBy(x => x.SettingId).FirstAsync();
            setting.DataRetentionPeriod = 1;
            setting.AuditLogRetention = 1;
            previousRunAt = setting.LastRetentionRunAtUtc;
            previousSummary = setting.LastRetentionSummary ?? string.Empty;

            var billedMonth = await db.Bills.AsNoTracking()
                .Where(bill => bill.BillingMonth < new DateOnly(2026, 12, 1))
                .OrderBy(bill => bill.BillingMonth)
                .Select(bill => new { bill.MeterId, bill.BillingMonth })
                .FirstAsync();
            var meterId = billedMonth.MeterId;
            var monthStartUtc = new DateTime(billedMonth.BillingMonth.Year, billedMonth.BillingMonth.Month, 1, 12, 0, 0, DateTimeKind.Utc);
            var readings = new[]
            {
                new MeterReading { MeterId = meterId, ReadingTime = monthStartUtc.AddDays(9), ReadingValue = 120m, Consumption = 10m, Source = "A02Test" },
                new MeterReading { MeterId = meterId, ReadingTime = monthStartUtc.AddDays(10), ReadingValue = 130m, Consumption = 10m, Source = "A02Test" },
                new MeterReading { MeterId = meterId, ReadingTime = new DateTime(1990, 1, 15, 12, 0, 0, DateTimeKind.Utc), ReadingValue = 20m, Consumption = 2m, Source = "A02Test" },
                new MeterReading { MeterId = meterId, ReadingTime = new DateTime(2099, 1, 15, 12, 0, 0, DateTimeKind.Utc), ReadingValue = 999m, Consumption = 1m, Source = "A02Test" }
            };
            db.MeterReadings.AddRange(readings);

            var actor = await db.Users.OrderBy(user => user.Id).FirstAsync();
            actorUserId = actor.Id;
            var audit = new AuditLog
            {
                UserId = actor.Id,
                Action = "A02.Test.Retention",
                Resource = "A02Test",
                Status = "Success",
                Timestamp = new DateTime(1990, 1, 15, 12, 0, 0, DateTimeKind.Utc)
            };
            db.AuditLogs.Add(audit);
            await db.SaveChangesAsync();

            billedReadingOneId = readings[0].ReadingId;
            billedReadingTwoId = readings[1].ReadingId;
            unbilledReadingId = readings[2].ReadingId;
            latestReadingId = readings[3].ReadingId;
            oldAuditLogId = audit.LogId;
        }

        RetentionRunResultDto preview;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRetentionService>();
            preview = await service.RunAsync(dryRun: true, actorUserId);
        }

        Assert.True(preview.ReadingsAffected >= 2);
        Assert.True(preview.AuditLogsAffected >= 1);
        Assert.True(preview.DryRun);
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.True(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == billedReadingOneId));
            Assert.True(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == billedReadingTwoId));
            Assert.True(await db.AuditLogs.AnyAsync(log => log.LogId == oldAuditLogId));
            var setting = await db.EnterpriseSettings.OrderBy(x => x.SettingId).FirstAsync();
            Assert.Equal(previousRunAt, setting.LastRetentionRunAtUtc);
            Assert.Equal(previousSummary, setting.LastRetentionSummary ?? string.Empty);
            Assert.False(await db.AuditLogs.AnyAsync(log => log.Action == "Retention.DryRun"));
        }

        // Force the final audit insert to fail after batch deletes have been staged; the transaction must restore both datasets and leave metadata untouched.
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRetentionService>();
            await Assert.ThrowsAsync<DbUpdateException>(() => service.RunAsync(dryRun: false, int.MaxValue));
        }
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.True(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == billedReadingOneId));
            Assert.True(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == billedReadingTwoId));
            Assert.True(await db.AuditLogs.AnyAsync(log => log.LogId == oldAuditLogId));
            var setting = await db.EnterpriseSettings.OrderBy(x => x.SettingId).FirstAsync();
            Assert.Equal(previousRunAt, setting.LastRetentionRunAtUtc);
            Assert.Equal(previousSummary, setting.LastRetentionSummary ?? string.Empty);
        }

        RetentionRunResultDto execution;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRetentionService>();
            execution = await service.RunAsync(dryRun: false, actorUserId);
        }

        Assert.False(execution.DryRun);
        Assert.True(execution.ReadingsAffected >= 2);
        Assert.True(execution.AuditLogsAffected >= 1);
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            Assert.False(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == billedReadingOneId));
            Assert.False(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == billedReadingTwoId));
            Assert.True(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == unbilledReadingId));
            Assert.True(await db.MeterReadings.AnyAsync(reading => reading.ReadingId == latestReadingId));
            Assert.False(await db.AuditLogs.AnyAsync(log => log.LogId == oldAuditLogId));
            Assert.True(await db.AuditLogs.AnyAsync(log => log.Action == "Retention.Execute"
                && log.UserId == actorUserId && log.Status == "Success"));
            var setting = await db.EnterpriseSettings.OrderBy(x => x.SettingId).FirstAsync();
            Assert.NotNull(setting.LastRetentionRunAtUtc);
            Assert.Contains("Cleanup completed", setting.LastRetentionSummary, StringComparison.Ordinal);
        }

        DateTime beforeEmptyRun;
        int executionsBeforeEmptyRun;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var setting = await db.EnterpriseSettings.OrderBy(x => x.SettingId).FirstAsync();
            beforeEmptyRun = setting.LastRetentionRunAtUtc!.Value;
            executionsBeforeEmptyRun = await db.AuditLogs.CountAsync(log => log.Action == "Retention.Execute");
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var service = scope.ServiceProvider.GetRequiredService<IRetentionService>();
            var repeated = await service.RunAsync(dryRun: false, actorUserId);
            Assert.Equal(0, repeated.ReadingsAffected);
            Assert.Equal(0, repeated.AuditLogsAffected);
        }

        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var setting = await db.EnterpriseSettings.OrderBy(x => x.SettingId).FirstAsync();
            Assert.True(setting.LastRetentionRunAtUtc >= beforeEmptyRun);
            Assert.Equal(executionsBeforeEmptyRun + 1, await db.AuditLogs.CountAsync(log => log.Action == "Retention.Execute"));
        }
    }

    private async Task<string> LoginAsRoleAsync(string roleName)
    {
        User user;
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var roleId = await db.Roles.Where(role => role.Name == roleName).Select(role => role.Id).FirstAsync();
            var userIds = db.UserRoles.Where(userRole => userRole.RoleId == roleId).Select(userRole => userRole.UserId);
            user = await db.Users.AsNoTracking()
                .Where(candidate => userIds.Contains(candidate.Id) && candidate.Status == "Active")
                .OrderBy(candidate => candidate.Id)
                .FirstAsync();
        }

        using var response = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(user.Email!, M03AuthWebAppFixture.SeedPassword));
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(payload);
        return payload!.AccessToken;
    }

    private static HttpRequestMessage CreatePreviewRequest(string token)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/EnterpriseSettings/retention/run")
        {
            Content = JsonContent.Create(new RetentionRunRequest(DryRun: true))
        };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }
}
