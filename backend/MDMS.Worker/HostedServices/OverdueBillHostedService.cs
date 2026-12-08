using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Periodically transitions unpaid Pending bills past their business-timezone DueDate
/// to Overdue and applies the one-time late fee via IBillingService.ProcessOverdueBillsAsync (M06.3).
/// </summary>
public sealed class OverdueBillHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<BillingSchedulerOptions> schedulerOptions,
    ILogger<OverdueBillHostedService> logger) : BackgroundService
{
    private readonly BillingSchedulerOptions _options = schedulerOptions.Value;
    private readonly SemaphoreSlim _executionLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled || !_options.EnableOverdueProcessing)
        {
            logger.LogInformation(
                "OverdueBillHostedService is disabled (BillingScheduler:Enabled={Enabled}, EnableOverdueProcessing={EnableOverdue}).",
                _options.Enabled,
                _options.EnableOverdueProcessing);
            return;
        }

        var interval = TimeSpan.FromMinutes(_options.OverdueCheckIntervalMinutes);
        using var timer = new PeriodicTimer(interval);

        logger.LogInformation(
            "Started OverdueBillHostedService (OverdueCheckIntervalMinutes={IntervalMinutes}, OverdueBatchSize={BatchSize}).",
            _options.OverdueCheckIntervalMinutes,
            _options.OverdueBatchSize);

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

    public async Task<int> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!await _executionLock.WaitAsync(0, cancellationToken))
        {
            logger.LogDebug("Skipping overlapping overdue bill processing cycle.");
            return 0;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.OperationTimeoutSeconds));

            await using var scope = scopeFactory.CreateAsyncScope();
            var billingService = scope.ServiceProvider.GetRequiredService<IBillingService>();
            var transitioned = await billingService.ProcessOverdueBillsAsync(timeoutCts.Token);

            if (transitioned > 0)
            {
                logger.LogInformation(
                    "Overdue bill processing cycle completed: TransitionedToOverdue={TransitionedCount}.",
                    transitioned);
            }

            return transitioned;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Graceful shutdown.
            return 0;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during scheduled overdue bill processing.");
            return 0;
        }
        finally
        {
            _executionLock.Release();
        }
    }
}
