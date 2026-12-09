using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>Runs the approved retention cleanup on a configurable schedule (A02).</summary>
public sealed class RetentionCleanupHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<RetentionSchedulerOptions> schedulerOptions,
    ILogger<RetentionCleanupHostedService> logger) : BackgroundService
{
    private readonly RetentionSchedulerOptions _options = schedulerOptions.Value;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled || !_options.DestructiveCleanupApproved)
        {
            logger.LogInformation(
                "Retention cleanup is disabled until both RetentionScheduler:Enabled and RetentionScheduler:DestructiveCleanupApproved are true.");
            return;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromHours(_options.CheckIntervalHours));
        logger.LogInformation("Started retention cleanup schedule (CheckIntervalHours={IntervalHours}, BatchSize={BatchSize}).", _options.CheckIntervalHours, _options.BatchSize);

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

    public async Task<RetentionRunResultDto?> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!_options.Enabled || !_options.DestructiveCleanupApproved)
        {
            return null;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<IRetentionService>();
            var result = await service.RunAsync(dryRun: false, actorUserId: null, cancellationToken);
            logger.LogInformation(
                "Retention cleanup completed. Deleted readings={Readings}, audit logs={AuditLogs}, preserved readings={Preserved}.",
                result.ReadingsAffected,
                result.AuditLogsAffected,
                result.ReadingsPreservedForBilling);
            return result;
        }
        catch (RetentionExecutionInProgressException)
        {
            logger.LogInformation("Skipping scheduled retention cleanup because another run is in progress.");
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Scheduled retention cleanup failed.");
            return null;
        }
    }
}
