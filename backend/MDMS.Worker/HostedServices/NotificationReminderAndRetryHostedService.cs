using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Periodically scans upcoming unpaid bill due dates for due-soon reminders and retries
/// transient email/SMS notification delivery failures (S01).
/// </summary>
public sealed class NotificationReminderAndRetryHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<NotificationDeliveryOptions> deliveryOptions,
    TimeProvider timeProvider,
    ILogger<NotificationReminderAndRetryHostedService> logger) : BackgroundService
{
    private readonly NotificationDeliveryOptions _options = deliveryOptions.Value;
    private readonly SemaphoreSlim _executionLock = new(1, 1);
    private DateTimeOffset? _lastReminderScanAtUtc;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("NotificationReminderAndRetryHostedService is disabled (NotificationDelivery:Enabled=false).");
            return;
        }

        var interval = TimeSpan.FromSeconds(_options.RetryIntervalSeconds);
        using var timer = new PeriodicTimer(interval);

        logger.LogInformation(
            "Started NotificationReminderAndRetryHostedService (RetryIntervalSeconds={RetryInterval}, ReminderScanIntervalMinutes={ScanMinutes}, DueReminderDaysBefore={DaysBefore}).",
            _options.RetryIntervalSeconds,
            _options.ReminderScanIntervalMinutes,
            _options.DueReminderDaysBefore);

        await RunOnceAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }

                await RunOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public async Task<(int RemindersStaged, int DeliveriesRetried)> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!await _executionLock.WaitAsync(0, cancellationToken))
        {
            logger.LogDebug("Skipping overlapping notification reminder/retry cycle.");
            return (0, 0);
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.OperationTimeoutSeconds));

            await using var scope = scopeFactory.CreateAsyncScope();
            var nowUtc = timeProvider.GetUtcNow();
            var remindersStaged = 0;

            var reminderInterval = TimeSpan.FromMinutes(Math.Max(1, _options.ReminderScanIntervalMinutes));
            if (_lastReminderScanAtUtc is null || (nowUtc - _lastReminderScanAtUtc.Value) >= reminderInterval)
            {
                var reminderScanner = scope.ServiceProvider.GetRequiredService<IDueReminderScanner>();
                remindersStaged = await reminderScanner.ScanAndStageDueSoonRemindersAsync(timeoutCts.Token);
                _lastReminderScanAtUtc = nowUtc;
            }

            var dispatcher = scope.ServiceProvider.GetRequiredService<INotificationDispatcher>();
            var deliveriesRetried = await dispatcher.RetryPendingDeliveriesAsync(timeoutCts.Token);

            if (remindersStaged > 0 || deliveriesRetried > 0)
            {
                logger.LogInformation(
                    "Notification maintenance cycle completed: RemindersStaged={RemindersStaged}, DeliveriesRetried={DeliveriesRetried}.",
                    remindersStaged,
                    deliveriesRetried);
            }

            return (remindersStaged, deliveriesRetried);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return (0, 0);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during notification reminder/retry cycle.");
            return (0, 0);
        }
        finally
        {
            _executionLock.Release();
        }
    }

    public override void Dispose()
    {
        _executionLock.Dispose();
        base.Dispose();
    }
}
