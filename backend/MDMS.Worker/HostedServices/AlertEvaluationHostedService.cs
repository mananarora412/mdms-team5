using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Periodically evaluates completed-day low consumption and inactive meters (A01).
/// Per-reading high-consumption and frequency checks run through IMeterReadingIngestor.
/// </summary>
public sealed class AlertEvaluationHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<AlertSchedulerOptions> schedulerOptions,
    ILogger<AlertEvaluationHostedService> logger) : BackgroundService
{
    private readonly AlertSchedulerOptions _options = schedulerOptions.Value;
    private readonly SemaphoreSlim _executionLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("AlertEvaluationHostedService is disabled (AlertScheduler:Enabled=false).");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(_options.CheckIntervalMinutes));
        logger.LogInformation(
            "Started AlertEvaluationHostedService (CheckIntervalMinutes={IntervalMinutes}).",
            _options.CheckIntervalMinutes);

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
            logger.LogDebug("Skipping overlapping scheduled alert evaluation.");
            return 0;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.OperationTimeoutSeconds));

            await using var scope = scopeFactory.CreateAsyncScope();
            var evaluator = scope.ServiceProvider.GetRequiredService<IAlertEvaluator>();
            return await evaluator.EvaluateInactiveMetersAsync(timeoutCts.Token);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 0;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during scheduled alert evaluation.");
            return 0;
        }
        finally
        {
            _executionLock.Release();
        }
    }
}
