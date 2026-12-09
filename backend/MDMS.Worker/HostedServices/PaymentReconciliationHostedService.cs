using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Periodically reconciles pending, ambiguous, and expired payment reservations
/// via IPaymentReconciliationService without relying on webhooks or RabbitMQ (M07.3).
/// </summary>
public sealed class PaymentReconciliationHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<PaymentReconciliationOptions> reconciliationOptions,
    ILogger<PaymentReconciliationHostedService> logger) : BackgroundService
{
    private readonly PaymentReconciliationOptions _options = reconciliationOptions.Value;
    private readonly SemaphoreSlim _executionLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled)
        {
            logger.LogInformation(
                "PaymentReconciliationHostedService is disabled (PaymentReconciliation:Enabled={Enabled}).",
                _options.Enabled);
            return;
        }

        var interval = TimeSpan.FromSeconds(_options.IntervalSeconds);
        using var timer = new PeriodicTimer(interval);

        logger.LogInformation(
            "Started PaymentReconciliationHostedService (IntervalSeconds={IntervalSeconds}, BatchSize={BatchSize}).",
            _options.IntervalSeconds,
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

    public async Task<PaymentReconciliationResult> RunOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!await _executionLock.WaitAsync(0, cancellationToken))
        {
            logger.LogDebug("Skipping overlapping payment reconciliation cycle.");
            return new PaymentReconciliationResult(0, 0, 0, 0, 0, 0, 0);
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.OperationTimeoutSeconds));

            await using var scope = scopeFactory.CreateAsyncScope();
            var reconciliationService = scope.ServiceProvider.GetRequiredService<IPaymentReconciliationService>();
            var result = await reconciliationService.ReconcilePendingPaymentsAsync(timeoutCts.Token);

            if (result.ScannedCount > 0)
            {
                logger.LogInformation(
                    "Payment reconciliation cycle completed: Scanned={Scanned}, Settled={Settled}, CapturedUnapplied={CapturedUnapplied}, Expired={Expired}, Failed={Failed}, StillPending={StillPending}, Errors={Errors}.",
                    result.ScannedCount,
                    result.SettledCount,
                    result.CapturedUnappliedCount,
                    result.ExpiredCount,
                    result.FailedCount,
                    result.StillPendingCount,
                    result.ErrorCount);
            }

            return result;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Graceful shutdown.
            return new PaymentReconciliationResult(0, 0, 0, 0, 0, 0, 0);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during scheduled payment reconciliation.");
            return new PaymentReconciliationResult(0, 0, 0, 0, 0, 0, 1);
        }
        finally
        {
            _executionLock.Release();
        }
    }
}
