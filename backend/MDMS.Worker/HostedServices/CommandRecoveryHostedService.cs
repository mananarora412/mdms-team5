using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Periodically recovers unpublished, stale queued, and stale processing meter commands from PostgreSQL.
/// </summary>
public sealed class CommandRecoveryHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<WorkerOptions> workerOptions,
    ILogger<CommandRecoveryHostedService> logger) : BackgroundService
{
    private readonly WorkerOptions _options = workerOptions.Value;
    private readonly SemaphoreSlim _cycleLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.EnableCommandConsumer || !_options.EnableCommandRecovery)
        {
            logger.LogInformation(
                "CommandRecoveryHostedService is disabled (EnableCommandConsumer={EnableConsumer}, EnableCommandRecovery={EnableRecovery}).",
                _options.EnableCommandConsumer,
                _options.EnableCommandRecovery);
            return;
        }

        var interval = TimeSpan.FromSeconds(_options.PendingPublishRecoveryIntervalSeconds);
        using var timer = new PeriodicTimer(interval);

        logger.LogInformation(
            "Started CommandRecoveryHostedService (IntervalSeconds={IntervalSeconds}, StaleClaimTimeoutSeconds={StaleClaimTimeoutSeconds}, StaleQueuedThresholdSeconds={StaleQueuedThresholdSeconds}, BatchSize={BatchSize}).",
            _options.PendingPublishRecoveryIntervalSeconds,
            _options.StaleClaimTimeoutSeconds,
            _options.StaleQueuedThresholdSeconds,
            _options.RecoveryBatchSize);

        // Run an initial recovery pass shortly after startup, then on the periodic timer.
        await RunRecoveryCycleAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }

                await RunRecoveryCycleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task RunRecoveryCycleAsync(CancellationToken cancellationToken)
    {
        if (!await _cycleLock.WaitAsync(0, cancellationToken))
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var recoveryService = scope.ServiceProvider.GetRequiredService<ICommandRecoveryService>();
            var recovered = await recoveryService.RecoverPendingAndStaleCommandsAsync(cancellationToken);
            if (recovered > 0)
            {
                logger.LogInformation("Command recovery cycle processed {RecoveredCount} command(s).", recovered);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during command recovery cycle.");
        }
        finally
        {
            _cycleLock.Release();
        }
    }
}
