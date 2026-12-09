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
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using MDMS.Worker.HostedServices;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Tests;

public sealed class S01NotificationsIntegrationTests : IAsyncLifetime
{
    private readonly string _testDatabaseName = $"mdms_s01_test_{Guid.NewGuid():N}";
    private string _testConnectionString = string.Empty;
    private ServiceProvider _serviceProvider = null!;
    private MutableTimeProvider _timeProvider = null!;
    private StubNotificationEmailSender _emailSender = null!;
    private StubSmsSender _smsSender = null!;

    private int _zoneAId;
    private int _zoneBId;
    private int _enterpriseAdminId;
    private int _zoneAdminAId;
    private int _zoneAdminBId;
    private int _consumerAId;
    private int _consumerBId;
    private int _meterAId;
    private int _meterBId;
    private int _billDueSoonId;
    private int _billOutsideWindowId;
    private int _billPaidInWindowId;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        _testConnectionString = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        }.ConnectionString;

        // 2026-12-09 10:00 IST (04:30 UTC)
        _timeProvider = new MutableTimeProvider(new DateTimeOffset(2026, 12, 9, 4, 30, 0, TimeSpan.Zero));
        _emailSender = new StubNotificationEmailSender();
        _smsSender = new StubSmsSender();

        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = _testConnectionString,
                ["BusinessEvents:Enabled"] = "true",
                ["BusinessEvents:PollIntervalSeconds"] = "5",
                ["BusinessEvents:BatchSize"] = "25",
                ["BusinessEvents:MaxAttempts"] = "3",
                ["BusinessEvents:LeaseSeconds"] = "30",
                ["NotificationDelivery:Enabled"] = "true",
                ["NotificationDelivery:MaxAttempts"] = "3",
                ["NotificationDelivery:RetryIntervalSeconds"] = "30",
                ["NotificationDelivery:ReminderScanIntervalMinutes"] = "60",
                ["NotificationDelivery:DueReminderDaysBefore"] = "3",
                ["NotificationDelivery:BatchSize"] = "50"
            })
            .Build();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IHostEnvironment>(new TestHostEnvironment("Development"));
        services.AddInfrastructure(config);
        services.RemoveAll<TimeProvider>();
        services.AddSingleton<TimeProvider>(_timeProvider);
        services.RemoveAll<INotificationEmailSender>();
        services.AddSingleton<INotificationEmailSender>(_emailSender);
        services.RemoveAll<ISmsSender>();
        services.AddSingleton<ISmsSender>(_smsSender);

        _serviceProvider = services.BuildServiceProvider();

        using var scope = _serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await db.Database.MigrateAsync();
        await SeedTestDataAsync(db);
    }

    public async Task DisposeAsync()
    {
        await _serviceProvider.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await DropDatabaseIfExistsAsync(_testConnectionString, _testDatabaseName);
    }

    [Fact]
    public void PreferenceHierarchy_EnterpriseAndZoneProhibitions_OverrideUserOptIn()
    {
        var enterpriseBlocked = new EnterpriseSetting { EmailNotifications = false, Smsnotifications = false };
        var zoneAllowed = new ZoneSetting { EmailNotifications = true, Smsnotifications = true };
        var userOptedIn = new UserNotificationPreference { EmailNotifications = true, Smsnotifications = true };

        var resolvedEnterpriseBlocked = NotificationPreferenceResolver.Resolve(enterpriseBlocked, zoneAllowed, userOptedIn);
        Assert.False(resolvedEnterpriseBlocked.EmailEnabled);
        Assert.False(resolvedEnterpriseBlocked.SmsEnabled);

        var enterpriseAllowed = new EnterpriseSetting { EmailNotifications = true, Smsnotifications = true };
        var zoneBlocked = new ZoneSetting { EmailNotifications = false, Smsnotifications = false };

        var resolvedZoneBlocked = NotificationPreferenceResolver.Resolve(enterpriseAllowed, zoneBlocked, userOptedIn);
        Assert.False(resolvedZoneBlocked.EmailEnabled);
        Assert.False(resolvedZoneBlocked.SmsEnabled);

        var userOptedOut = new UserNotificationPreference { EmailNotifications = false, Smsnotifications = false };
        var resolvedUserOptOut = NotificationPreferenceResolver.Resolve(enterpriseAllowed, zoneAllowed, userOptedOut);
        Assert.False(resolvedUserOptOut.EmailEnabled);
        Assert.False(resolvedUserOptOut.SmsEnabled);

        var resolvedAllEnabled = NotificationPreferenceResolver.Resolve(enterpriseAllowed, zoneAllowed, userOptedIn);
        Assert.True(resolvedAllEnabled.EmailEnabled);
        Assert.True(resolvedAllEnabled.SmsEnabled);
    }

    [Fact]
    public void OptionsValidation_EnforcesBounds()
    {
        Assert.True(BusinessEventOptions.TryValidate(new BusinessEventOptions(), out _));
        Assert.False(BusinessEventOptions.TryValidate(new BusinessEventOptions { PollIntervalSeconds = 0 }, out _));
        Assert.False(BusinessEventOptions.TryValidate(new BusinessEventOptions { LeaseSeconds = 5 }, out _));

        Assert.True(NotificationDeliveryOptions.TryValidate(new NotificationDeliveryOptions(), out _));
        Assert.False(NotificationDeliveryOptions.TryValidate(new NotificationDeliveryOptions { MaxAttempts = 0 }, out _));
        Assert.False(NotificationDeliveryOptions.TryValidate(new NotificationDeliveryOptions { DueReminderDaysBefore = -1 }, out _));
    }

    [Fact]
    public async Task DispatchAndIdempotency_RespectsPreferencesAndDoesNotDuplicateEvents()
    {
        _emailSender.Reset();
        _smsSender.Reset();
        _emailSender.NextResults.Enqueue(new EmailSendResult(true, EmailDeliveryStatuses.Sent));

        var billEventId = $"bill-generated:{_billDueSoonId}:pref-test";
        var corr = Guid.NewGuid();

        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var publisher = scope.ServiceProvider.GetRequiredService<IBusinessEventPublisher>();
            publisher.Stage(new BusinessEventEnvelope<BillGeneratedPayload>(
                EventId: billEventId,
                EventType: "BillGenerated",
                SchemaVersion: 1,
                OccurredAtUtc: _timeProvider.GetUtcNow().UtcDateTime,
                CorrelationId: corr,
                Payload: new BillGeneratedPayload(
                    _billDueSoonId,
                    _meterAId,
                    _consumerAId,
                    _zoneAId,
                    new DateOnly(2026, 12, 1),
                    1276.80m,
                    "INR",
                    new DateOnly(2026, 12, 11))));
            await db.SaveChangesAsync();
        }

        // Enterprise SMS is false while ConsumerA opted into SMS=true -> Email sends once, SMS must be SuppressedByPreference.
        using (var scope = _serviceProvider.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IBusinessEventProcessor>();
            var processed = await processor.ProcessPendingAsync(10);
            Assert.Equal(1, processed);

            // Duplicate dispatch call with same EventId must not duplicate Notification/Delivery or re-send email.
            var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var ev = await db.BusinessEvents.AsNoTracking().SingleAsync(e => e.EventId == billEventId);
            await dispatcher.DispatchEventAsync(ev.EventId, ev.EventType, ev.PayloadJson, ev.CorrelationId);
            Assert.Equal(0, await processor.ProcessPendingAsync(10));
        }

        Assert.Single(_emailSender.SentCalls);
        Assert.Empty(_smsSender.SentCalls);

        using (var verifyScope = _serviceProvider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var notifications = await db.Notifications.Where(n => n.EventId == billEventId).ToListAsync();
            var notification = Assert.Single(notifications);
            Assert.Equal(_consumerAId, notification.UserId);
            Assert.False(notification.IsRead);
            Assert.Equal("Billing", notification.Type);

            var deliveries = await db.NotificationDeliveries
                .Where(d => d.EventId == billEventId)
                .OrderBy(d => d.Channel)
                .ToListAsync();
            Assert.Equal(3, deliveries.Count);

            var email = deliveries.Single(d => d.Channel == "Email");
            var inApp = deliveries.Single(d => d.Channel == "InApp");
            var sms = deliveries.Single(d => d.Channel == "Sms");

            Assert.Equal("ConfirmedDelivered", inApp.Status);
            Assert.Equal("ProviderAccepted", email.Status);
            Assert.NotNull(email.ProviderAcceptedAtUtc);
            Assert.Null(email.ConfirmedDeliveredAtUtc);
            Assert.Equal("SuppressedByPreference", sms.Status);
        }
    }

    [Fact]
    public async Task CriticalAlert_NotifiesOwnerAndAssignedZoneAdminOnly_WarningNotifiesOwnerOnly()
    {
        _emailSender.Reset();
        _smsSender.Reset();

        int warningAlertId;
        int criticalAlertId;

        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var ent = await db.EnterpriseSettings.FirstAsync();
            ent.EmailNotifications = true;
            ent.Smsnotifications = true;
            var zoneA = await db.ZoneSettings.FirstAsync(z => z.ZoneId == _zoneAId);
            zoneA.EmailNotifications = true;
            zoneA.Smsnotifications = true;

            var warningAlert = new Alert
            {
                ZoneId = _zoneAId,
                MeterId = _meterAId,
                Title = "High consumption warning",
                Severity = "Warning",
                Status = "Open",
                RuleType = "HighConsumption",
                ObservedValue = 32m,
                ThresholdValue = 25m,
                CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
            };
            var criticalAlert = new Alert
            {
                ZoneId = _zoneAId,
                MeterId = _meterAId,
                Title = "Inactive meter critical",
                Severity = "Critical",
                Status = "Open",
                RuleType = "InactiveMeter",
                ObservedValue = 45m,
                ThresholdValue = 30m,
                CreatedAt = _timeProvider.GetUtcNow().UtcDateTime
            };
            db.Alerts.AddRange(warningAlert, criticalAlert);
            await db.SaveChangesAsync();
            warningAlertId = warningAlert.AlertId;
            criticalAlertId = criticalAlert.AlertId;

            var publisher = scope.ServiceProvider.GetRequiredService<IBusinessEventPublisher>();
            publisher.Stage(new BusinessEventEnvelope<AlertCreatedPayload>(
                $"alert-created:{warningAlertId}",
                "AlertCreated",
                1,
                _timeProvider.GetUtcNow().UtcDateTime,
                Guid.NewGuid(),
                new AlertCreatedPayload(warningAlertId, _zoneAId, _meterAId, _consumerAId, "HighConsumption", "Warning", 32m, 25m, _timeProvider.GetUtcNow().UtcDateTime)));
            publisher.Stage(new BusinessEventEnvelope<AlertCreatedPayload>(
                $"alert-created:{criticalAlertId}",
                "AlertCreated",
                1,
                _timeProvider.GetUtcNow().UtcDateTime,
                Guid.NewGuid(),
                new AlertCreatedPayload(criticalAlertId, _zoneAId, _meterAId, _consumerAId, "InactiveMeter", "Critical", 45m, 30m, _timeProvider.GetUtcNow().UtcDateTime)));
            await db.SaveChangesAsync();
        }

        // Queue simulated SMS responses for ConsumerA (Warning + Critical) and ZoneAdminA (Critical)
        _smsSender.NextResults.Enqueue(SmsSendResult.Simulated("sim-1"));
        _smsSender.NextResults.Enqueue(SmsSendResult.Simulated("sim-2"));
        _smsSender.NextResults.Enqueue(SmsSendResult.Simulated("sim-3"));

        using (var scope = _serviceProvider.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IBusinessEventProcessor>();
            Assert.Equal(2, await processor.ProcessPendingAsync(10));
        }

        using (var verifyScope = _serviceProvider.CreateScope())
        {
            var db = verifyScope.ServiceProvider.GetRequiredService<MdmsDbContext>();

            var warningRecipients = await db.Notifications
                .Where(n => n.EventId == $"alert-created:{warningAlertId}")
                .Select(n => n.UserId)
                .ToListAsync();
            Assert.Equal([_consumerAId], warningRecipients);

            var criticalRecipients = await db.Notifications
                .Where(n => n.EventId == $"alert-created:{criticalAlertId}")
                .Select(n => n.UserId)
                .OrderBy(id => id)
                .ToListAsync();
            Assert.Contains(_consumerAId, criticalRecipients);
            Assert.Contains(_zoneAdminAId, criticalRecipients);
            Assert.DoesNotContain(_zoneAdminBId, criticalRecipients);
            Assert.DoesNotContain(_consumerBId, criticalRecipients);

            // Simulated SMS must record Status='Simulated' (never ConfirmedDelivered)
            var simDeliveries = await db.NotificationDeliveries
                .Where(d => d.EventId == $"alert-created:{criticalAlertId}" && d.Channel == "Sms")
                .ToListAsync();
            Assert.Contains(simDeliveries, d => d.RecipientUserId == _consumerAId && d.Status == "Simulated");
        }
    }

    [Fact]
    public async Task TransientFailure_RetriesWithBoundedAttempts_AndPermanentFailureStops()
    {
        _emailSender.Reset();
        _smsSender.Reset();

        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var ent = await db.EnterpriseSettings.FirstAsync();
            ent.EmailNotifications = true;
            ent.Smsnotifications = true;
            var zoneA = await db.ZoneSettings.FirstAsync(z => z.ZoneId == _zoneAId);
            zoneA.EmailNotifications = true;
            zoneA.Smsnotifications = true;
            await db.SaveChangesAsync();
        }

        // First email attempt fails; retry succeeds. First SMS fails permanently (non-retryable).
        _emailSender.NextResults.Enqueue(new EmailSendResult(false, EmailDeliveryStatuses.Failed, "SMTP transient 421"));
        _emailSender.NextResults.Enqueue(new EmailSendResult(true, EmailDeliveryStatuses.Sent));
        _smsSender.NextResults.Enqueue(SmsSendResult.Failed(SmsErrorCodes.ProviderRejected, "DLT template mismatch", isRetryable: false));

        var paymentEventId = "payment-failed:retry-test-1";
        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var tx = new PaymentTransaction
            {
                BillId = _billDueSoonId,
                UserId = _consumerAId,
                Provider = "Mock",
                PaymentMethod = "UPI",
                Amount = 500m,
                AmountMinorUnits = 50000,
                Currency = "INR",
                Status = "Failed",
                IdempotencyKey = $"idem-{Guid.NewGuid():N}",
                ReservedAmount = 500m,
                FailureReason = "Simulated failure",
                CreatedAtUtc = _timeProvider.GetUtcNow().UtcDateTime,
                ConcurrencyStamp = Guid.NewGuid()
            };
            db.PaymentTransactions.Add(tx);
            await db.SaveChangesAsync();

            var publisher = scope.ServiceProvider.GetRequiredService<IBusinessEventPublisher>();
            publisher.Stage(new BusinessEventEnvelope<PaymentFailedPayload>(
                paymentEventId,
                "PaymentFailed",
                1,
                _timeProvider.GetUtcNow().UtcDateTime,
                Guid.NewGuid(),
                new PaymentFailedPayload(tx.PaymentTransactionId, _billDueSoonId, _consumerAId, 500m, "INR", "Mock", "Simulated failure", _timeProvider.GetUtcNow().UtcDateTime)));
            await db.SaveChangesAsync();
        }

        using (var scope = _serviceProvider.CreateScope())
        {
            var processor = scope.ServiceProvider.GetRequiredService<IBusinessEventProcessor>();
            Assert.Equal(1, await processor.ProcessPendingAsync(10));

            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            // InApp still succeeded even though Email & SMS failed
            var inApp = await db.NotificationDeliveries.SingleAsync(d => d.EventId == paymentEventId && d.Channel == "InApp");
            var email = await db.NotificationDeliveries.SingleAsync(d => d.EventId == paymentEventId && d.Channel == "Email");
            var sms = await db.NotificationDeliveries.SingleAsync(d => d.EventId == paymentEventId && d.Channel == "Sms");

            Assert.Equal("ConfirmedDelivered", inApp.Status);
            Assert.Equal("RetryableFailed", email.Status);
            Assert.Equal(1, email.AttemptCount);
            Assert.NotNull(email.NextAttemptAtUtc);
            Assert.Equal("TerminalFailed", sms.Status);
            Assert.Equal(1, sms.AttemptCount);
        }

        // Advance time past backoff window -> retry succeeds for Email; TerminalFailed SMS is not retried.
        _timeProvider.SetUtcNow(_timeProvider.GetUtcNow().AddMinutes(2));

        using (var retryScope = _serviceProvider.CreateScope())
        {
            var dispatcher = retryScope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
            var retried = await dispatcher.RetryPendingDeliveriesAsync();
            Assert.Equal(1, retried);

            var db = retryScope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var email = await db.NotificationDeliveries.SingleAsync(d => d.EventId == paymentEventId && d.Channel == "Email");
            var sms = await db.NotificationDeliveries.SingleAsync(d => d.EventId == paymentEventId && d.Channel == "Sms");
            Assert.Equal("ProviderAccepted", email.Status);
            Assert.Equal(2, email.AttemptCount);
            Assert.Equal("TerminalFailed", sms.Status);
            Assert.Equal(1, sms.AttemptCount);
        }
    }

    [Fact]
    public async Task DueReminderScanner_RespectsDueDateBoundary_AndDeduplicates()
    {
        using var scope = _serviceProvider.CreateScope();
        var scanner = scope.ServiceProvider.GetRequiredService<IDueReminderScanner>();
        var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();

        // 2026-12-09 IST with DueReminderDaysBefore=3 covers 2026-12-09 .. 2026-12-12.
        var stagedFirst = await scanner.ScanAndStageDueSoonRemindersAsync();
        Assert.Equal(1, stagedFirst);

        var expectedEventId = $"bill-due-soon:{_billDueSoonId}:20261211";
        Assert.Single(await db.BusinessEvents.Where(e => e.EventId == expectedEventId).ToListAsync());
        Assert.Empty(await db.BusinessEvents.Where(e => e.EventId.StartsWith($"bill-due-soon:{_billOutsideWindowId}:")).ToListAsync());
        Assert.Empty(await db.BusinessEvents.Where(e => e.EventId.StartsWith($"bill-due-soon:{_billPaidInWindowId}:")).ToListAsync());

        // Repeat scan produces 0 duplicates
        var stagedSecond = await scanner.ScanAndStageDueSoonRemindersAsync();
        Assert.Equal(0, stagedSecond);

        // Hosted service RunOnceAsync also executes cleanly
        var maintenanceHosted = new NotificationReminderAndRetryHostedService(
            scope.ServiceProvider.GetRequiredService<IServiceScopeFactory>(),
            Options.Create(new NotificationDeliveryOptions { Enabled = true, DueReminderDaysBefore = 3, ReminderScanIntervalMinutes = 60 }),
            _timeProvider,
            NullLogger<NotificationReminderAndRetryHostedService>.Instance);
        var (reminders, _) = await maintenanceHosted.RunOnceAsync();
        Assert.Equal(0, reminders);
    }

    [Fact]
    public async Task NotificationEndpoints_PersistUnreadState_AndDenyCrossUserDeliveryAccess()
    {
        using var factory = new WebApplicationFactory<Program>().WithWebHostBuilder(webHost =>
        {
            webHost.UseEnvironment("Development");
            webHost.UseSetting("ConnectionStrings:DefaultConnection", _testConnectionString);
            webHost.UseSetting("Jwt:Issuer", M03AuthWebAppFixture.TestIssuer);
            webHost.UseSetting("Jwt:Audience", M03AuthWebAppFixture.TestAudience);
            webHost.UseSetting("Jwt:SigningKey", M03AuthWebAppFixture.TestSigningKey);
            webHost.UseSetting("Jwt:AccessTokenLifetimeMinutes", "30");
            webHost.UseSetting("Cors:AllowedOrigins:0", "http://localhost:5173");
            webHost.UseSetting("AuthRateLimiting:LoginPermitLimit", "100");
            webHost.UseSetting("AuthRateLimiting:LoginWindowSeconds", "60");
        });

        // Stage and process a BillGenerated event for ConsumerA
        var eventId = $"bill-generated:{_billDueSoonId}:api-test";
        using (var scope = _serviceProvider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var publisher = scope.ServiceProvider.GetRequiredService<IBusinessEventPublisher>();
            publisher.Stage(new BusinessEventEnvelope<BillGeneratedPayload>(
                eventId,
                "BillGenerated",
                1,
                _timeProvider.GetUtcNow().UtcDateTime,
                Guid.NewGuid(),
                new BillGeneratedPayload(_billDueSoonId, _meterAId, _consumerAId, _zoneAId, new DateOnly(2026, 12, 1), 950m, "INR", new DateOnly(2026, 12, 11))));
            await db.SaveChangesAsync();

            var processor = scope.ServiceProvider.GetRequiredService<IBusinessEventProcessor>();
            await processor.ProcessPendingAsync(10);
        }

        using var client = factory.CreateClient();
        var consumerAToken = await LoginAsync(client, "s01.consumer.a@test.local", M03AuthWebAppFixture.SeedPassword);
        var consumerBToken = await LoginAsync(client, "s01.consumer.b@test.local", M03AuthWebAppFixture.SeedPassword);
        var zoneAdminAToken = await LoginAsync(client, "s01.zone.a@test.local", M03AuthWebAppFixture.SeedPassword);
        var enterpriseToken = await LoginAsync(client, "s01.enterprise@test.local", M03AuthWebAppFixture.SeedPassword);

        // ConsumerA sees unread count = 1, can query own deliveries, and can mark read
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerAToken);
        var unreadBefore = await client.GetFromJsonAsync<UnreadCountDto>("/api/notifications/unread-count");
        Assert.NotNull(unreadBefore);
        Assert.Equal(1, unreadBefore.UnreadCount);

        var ownDeliveries = await client.GetFromJsonAsync<PagedResult<NotificationDeliveryDto>>("/api/notifications/deliveries/paged?page=1&pageSize=10");
        Assert.NotNull(ownDeliveries);
        Assert.Equal(3, ownDeliveries.TotalCount);
        Assert.All(ownDeliveries.Items, d => Assert.Equal(_consumerAId, d.RecipientUserId));

        // Cross-user denial: ConsumerB cannot query ConsumerA's deliveries or mark ConsumerA's notification read
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerBToken);
        var crossDeliveryResponse = await client.GetAsync($"/api/notifications/deliveries/paged?userId={_consumerAId}");
        Assert.Equal(HttpStatusCode.Forbidden, crossDeliveryResponse.StatusCode);

        var consumerAFirstNotifId = ownDeliveries.Items[0].NotificationId!.Value;
        var crossMarkResponse = await client.PatchAsync($"/api/notifications/{consumerAFirstNotifId}/read", null);
        Assert.Equal(HttpStatusCode.Forbidden, crossMarkResponse.StatusCode);

        // Cross-user denial for ZoneAdmin querying ConsumerA deliveries
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", zoneAdminAToken);
        var zoneCrossDelivery = await client.GetAsync($"/api/notifications/deliveries/paged?userId={_consumerAId}");
        Assert.Equal(HttpStatusCode.Forbidden, zoneCrossDelivery.StatusCode);

        // EnterpriseAdmin can query ConsumerA deliveries
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", enterpriseToken);
        var enterpriseResp = await client.GetFromJsonAsync<PagedResult<NotificationDeliveryDto>>(
            $"/api/notifications/deliveries/paged?userId={_consumerAId}&channel=Email");
        Assert.NotNull(enterpriseResp);
        var emailDelivery = Assert.Single(enterpriseResp.Items);
        Assert.Equal("Email", emailDelivery.Channel);

        // ConsumerA marks notification read -> unread count persists at 0
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", consumerAToken);
        var markResp = await client.PatchAsync($"/api/notifications/{consumerAFirstNotifId}/read", null);
        Assert.Equal(HttpStatusCode.OK, markResp.StatusCode);
        var unreadAfter = await client.GetFromJsonAsync<UnreadCountDto>("/api/notifications/unread-count");
        Assert.NotNull(unreadAfter);
        Assert.Equal(0, unreadAfter.UnreadCount);
    }

    private static async Task<string> LoginAsync(HttpClient client, string email, string password)
    {
        var response = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest(email, password));
        response.EnsureSuccessStatusCode();
        var login = await response.Content.ReadFromJsonAsync<LoginResponse>();
        Assert.NotNull(login);
        return login.AccessToken;
    }

    private async Task SeedTestDataAsync(MdmsDbContext db)
    {
        db.EnterpriseSettings.Add(new EnterpriseSetting
        {
            TimeZone = "Asia/Kolkata",
            Currency = "INR",
            EmailNotifications = true,
            Smsnotifications = false,
            TariffMode = "Slab",
            FixedTariffRate = 5.00m,
            DateFormat = "dd/MM/yyyy"
        });

        var zoneA = new Zone { ZoneName = "S01 Zone A", Location = "Mangalore", Pincode = "575001", Status = "Active" };
        var zoneB = new Zone { ZoneName = "S01 Zone B", Location = "Udupi", Pincode = "576101", Status = "Active" };
        db.Zones.AddRange(zoneA, zoneB);
        await db.SaveChangesAsync();
        _zoneAId = zoneA.ZoneId;
        _zoneBId = zoneB.ZoneId;

        db.ZoneSettings.AddRange(
            ZoneSettingDefaults.CreateDefault(_zoneAId),
            ZoneSettingDefaults.CreateDefault(_zoneBId));

        using var scope = _serviceProvider.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<int>>>();
        var roleAssignment = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

        foreach (var roleName in new[] { MdmsRoles.EnterpriseAdmin, MdmsRoles.ZoneAdmin, MdmsRoles.Consumer })
        {
            if (!await roleManager.RoleExistsAsync(roleName))
            {
                await roleManager.CreateAsync(new IdentityRole<int>(roleName));
            }
        }

        async Task<User> CreateUserAsync(string email, string fullName, string phone, string role, int? zoneId)
        {
            var user = new User
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                FullName = fullName,
                PhoneNumber = phone,
                Status = "Active",
                ZoneId = zoneId
            };
            var created = await userManager.CreateAsync(user, M03AuthWebAppFixture.SeedPassword);
            Assert.True(created.Succeeded, string.Join("; ", created.Errors.Select(e => e.Description)));
            await roleAssignment.SetSingleRoleAsync(user, role);
            return user;
        }

        var enterprise = await CreateUserAsync("s01.enterprise@test.local", "S01 Enterprise", "9845011111", MdmsRoles.EnterpriseAdmin, null);
        var zoneAdminA = await CreateUserAsync("s01.zone.a@test.local", "S01 Zone Admin A", "9845022222", MdmsRoles.ZoneAdmin, _zoneAId);
        var zoneAdminB = await CreateUserAsync("s01.zone.b@test.local", "S01 Zone Admin B", "9845033333", MdmsRoles.ZoneAdmin, _zoneBId);
        var consumerA = await CreateUserAsync("s01.consumer.a@test.local", "S01 Consumer A", "9845044444", MdmsRoles.Consumer, _zoneAId);
        var consumerB = await CreateUserAsync("s01.consumer.b@test.local", "S01 Consumer B", "9845055555", MdmsRoles.Consumer, _zoneBId);

        _enterpriseAdminId = enterprise.Id;
        _zoneAdminAId = zoneAdminA.Id;
        _zoneAdminBId = zoneAdminB.Id;
        _consumerAId = consumerA.Id;
        _consumerBId = consumerB.Id;

        db.UserNotificationPreferences.AddRange(
            new UserNotificationPreference { UserId = _consumerAId, EmailNotifications = true, Smsnotifications = true },
            new UserNotificationPreference { UserId = _zoneAdminAId, EmailNotifications = true, Smsnotifications = true },
            new UserNotificationPreference { UserId = _consumerBId, EmailNotifications = false, Smsnotifications = false });

        var meterA = new Meter { OwnerUserId = _consumerAId, ZoneId = _zoneAId, MeterNumber = "S01-MTR-A", Status = "Active" };
        var meterB = new Meter { OwnerUserId = _consumerBId, ZoneId = _zoneBId, MeterNumber = "S01-MTR-B", Status = "Active" };
        db.Meters.AddRange(meterA, meterB);
        await db.SaveChangesAsync();
        _meterAId = meterA.MeterId;
        _meterBId = meterB.MeterId;

        var billDueSoon = new Bill
        {
            MeterId = _meterAId,
            UserId = _consumerAId,
            BillingMonth = new DateOnly(2026, 12, 1),
            BillingPeriodStart = new DateOnly(2026, 12, 1),
            BillingPeriodEnd = new DateOnly(2026, 12, 8),
            TotalConsumption = 100m,
            TariffMode = "Slab",
            TariffSnapshotJson = "{\"mode\":\"Slab\"}",
            EnergyCharge = 350m,
            FixedCharge = 50m,
            TaxAmount = 20m,
            LateFee = 0m,
            TotalAmount = 420m,
            Currency = "INR",
            DueDate = new DateOnly(2026, 12, 11),
            Status = "Pending",
            GeneratedAtUtc = _timeProvider.GetUtcNow().UtcDateTime,
            ConcurrencyStamp = Guid.NewGuid()
        };
        var billOutsideWindow = new Bill
        {
            MeterId = _meterBId,
            UserId = _consumerBId,
            BillingMonth = new DateOnly(2026, 12, 1),
            BillingPeriodStart = new DateOnly(2026, 12, 1),
            BillingPeriodEnd = new DateOnly(2026, 12, 8),
            TotalConsumption = 50m,
            TariffMode = "Slab",
            TariffSnapshotJson = "{\"mode\":\"Slab\"}",
            EnergyCharge = 175m,
            FixedCharge = 50m,
            TaxAmount = 11.25m,
            LateFee = 0m,
            TotalAmount = 236.25m,
            Currency = "INR",
            DueDate = new DateOnly(2026, 12, 20),
            Status = "Pending",
            GeneratedAtUtc = _timeProvider.GetUtcNow().UtcDateTime,
            ConcurrencyStamp = Guid.NewGuid()
        };
        var billPaidInWindow = new Bill
        {
            MeterId = _meterAId,
            UserId = _consumerAId,
            BillingMonth = new DateOnly(2026, 11, 1),
            BillingPeriodStart = new DateOnly(2026, 11, 1),
            BillingPeriodEnd = new DateOnly(2026, 11, 30),
            TotalConsumption = 80m,
            TariffMode = "Slab",
            TariffSnapshotJson = "{\"mode\":\"Slab\"}",
            EnergyCharge = 280m,
            FixedCharge = 50m,
            TaxAmount = 16.50m,
            LateFee = 0m,
            TotalAmount = 346.50m,
            Currency = "INR",
            DueDate = new DateOnly(2026, 12, 10),
            Status = "Paid",
            PaidOn = new DateOnly(2026, 12, 5),
            GeneratedAtUtc = _timeProvider.GetUtcNow().UtcDateTime,
            ConcurrencyStamp = Guid.NewGuid()
        };

        db.Bills.AddRange(billDueSoon, billOutsideWindow, billPaidInWindow);
        await db.SaveChangesAsync();
        _billDueSoonId = billDueSoon.BillId;
        _billOutsideWindowId = billOutsideWindow.BillId;
        _billPaidInWindowId = billPaidInWindow.BillId;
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
            .Build();

        return config.GetConnectionString("DefaultConnection")
            ?? throw new InvalidOperationException("No PostgreSQL connection string found for integration tests.");
    }

    private static async Task DropDatabaseIfExistsAsync(string connectionString, string databaseName)
    {
        if (string.IsNullOrWhiteSpace(connectionString)) return;
        try
        {
            var adminBuilder = new NpgsqlConnectionStringBuilder(connectionString) { Database = "postgres" };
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
        }
    }

    private sealed class StubNotificationEmailSender : INotificationEmailSender
    {
        public List<(string Email, string Name, string Subject)> SentCalls { get; } = [];
        public Queue<EmailSendResult> NextResults { get; } = new();

        public void Reset()
        {
            SentCalls.Clear();
            NextResults.Clear();
        }

        public Task<EmailSendResult> SendNotificationEmailAsync(
            string recipientEmail,
            string recipientName,
            string subject,
            string htmlBody,
            string plainTextBody,
            CancellationToken cancellationToken = default)
        {
            SentCalls.Add((recipientEmail, recipientName, subject));
            return Task.FromResult(NextResults.Count > 0
                ? NextResults.Dequeue()
                : new EmailSendResult(true, EmailDeliveryStatuses.SimulatedInDevelopment));
        }
    }

    private sealed class StubSmsSender : ISmsSender
    {
        public List<(string Phone, string Message, string? TemplateId)> SentCalls { get; } = [];
        public Queue<SmsSendResult> NextResults { get; } = new();

        public void Reset()
        {
            SentCalls.Clear();
            NextResults.Clear();
        }

        public Task<SmsSendResult> SendAsync(
            string phoneNumber,
            string message,
            string? templateId = null,
            CancellationToken cancellationToken = default)
        {
            SentCalls.Add((phoneNumber, message, templateId));
            return Task.FromResult(NextResults.Count > 0
                ? NextResults.Dequeue()
                : SmsSendResult.Simulated($"sim-{Guid.NewGuid():N}"));
        }
    }

    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void SetUtcNow(DateTimeOffset utcNow) => _now = utcNow;
    }

    private sealed class TestHostEnvironment(string environmentName) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = environmentName;
        public string ApplicationName { get; set; } = "MDMS.Tests";
        public string ContentRootPath { get; set; } = AppContext.BaseDirectory;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
