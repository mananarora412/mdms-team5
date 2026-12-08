using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Periodically runs bounded smart meter reading simulation cycles when Simulator:Enabled is true.
/// </summary>
public sealed class ReadingSimulatorHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<SimulatorOptions> simulatorOptions,
    ILogger<ReadingSimulatorHostedService> logger) : BackgroundService
{
    private readonly SimulatorOptions _options = simulatorOptions.Value;
    private readonly SemaphoreSlim _cycleLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation("ReadingSimulatorHostedService is disabled (Simulator:Enabled=false).");
            return;
        }

        var interval = TimeSpan.FromSeconds(_options.IntervalSeconds);
        using var timer = new PeriodicTimer(interval);

        logger.LogInformation(
            "Started ReadingSimulatorHostedService (IntervalSeconds={IntervalSeconds}, MaxMetersPerCycle={MaxMeters}, Strategy={Strategy}, EnableSpikes={EnableSpikes}, EnableGaps={EnableGaps}).",
            _options.IntervalSeconds,
            _options.EffectiveMaxMetersPerCycle,
            _options.MeterSelectionStrategy,
            _options.EnableSpikes,
            _options.EnableGaps);

        await RunCycleSafelyAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }

                await RunCycleSafelyAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    private async Task RunCycleSafelyAsync(CancellationToken cancellationToken)
    {
        if (!await _cycleLock.WaitAsync(0, cancellationToken))
        {
            logger.LogDebug("Skipping overlapping simulator cycle.");
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var simulator = scope.ServiceProvider.GetRequiredService<IReadingSimulatorService>();
            var result = await simulator.RunCycleAsync(cancellationToken);

            if (result.IngestedCount > 0 || result.FailedCount > 0)
            {
                logger.LogInformation(
                    "Simulator cycle completed: Active={ActiveCount}, Selected={SelectedCount}, Ingested={IngestedCount}, Duplicates={DuplicateCount}, Gaps={GapCount}, Failed={FailedCount}, ExpectedCadenceSec={ExpectedCadenceSec}.",
                    result.ActiveMeterCount,
                    result.SelectedCount,
                    result.IngestedCount,
                    result.DuplicateCount,
                    result.SkippedGapCount,
                    result.FailedCount,
                    result.EffectiveExpectedReportingIntervalSeconds);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Graceful shutdown.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during reading simulator cycle.");
        }
        finally
        {
            _cycleLock.Release();
        }
    }
}
