using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Polls durable PostgreSQL BusinessEvents and dispatches preference-aware notifications
/// via IBusinessEventProcessor (S01).
/// </summary>
public sealed class BusinessEventProcessorHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<BusinessEventOptions> businessEventOptions,
    ILogger<BusinessEventProcessorHostedService> logger) : BackgroundService
{
    private readonly BusinessEventOptions _options = businessEventOptions.Value;
    private readonly SemaphoreSlim _executionLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("BusinessEventProcessorHostedService is disabled (BusinessEvents:Enabled=false).");
            return;
        }

        var interval = TimeSpan.FromSeconds(_options.PollIntervalSeconds);
        using var timer = new PeriodicTimer(interval);

        logger.LogInformation(
            "Started BusinessEventProcessorHostedService (PollIntervalSeconds={IntervalSeconds}, BatchSize={BatchSize}).",
            _options.PollIntervalSeconds,
            _options.BatchSize);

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
            logger.LogDebug("Skipping overlapping business event processing cycle.");
            return 0;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.OperationTimeoutSeconds));

            await using var scope = scopeFactory.CreateAsyncScope();
            var processor = scope.ServiceProvider.GetRequiredService<IBusinessEventProcessor>();
            var processed = await processor.ProcessPendingAsync(_options.BatchSize, timeoutCts.Token);

            if (processed > 0)
            {
                logger.LogInformation(
                    "Business event processing cycle completed: Processed={ProcessedCount}.",
                    processed);
            }

            return processed;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return 0;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during BusinessEvent processing cycle.");
            return 0;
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
