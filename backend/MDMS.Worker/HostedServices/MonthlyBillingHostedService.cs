using MDMS.Application.Billing;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Worker.HostedServices;

/// <summary>
/// Periodically triggers automatic monthly meter-level bill generation on the 1st of each month
/// (or bounded catch-up for the latest eligible completed month when EnableMissedScheduleCatchUp is true)
/// in the configured business timezone (M06.3).
/// </summary>
public sealed class MonthlyBillingHostedService(
    IServiceScopeFactory scopeFactory,
    IOptions<BillingSchedulerOptions> schedulerOptions,
    TimeProvider timeProvider,
    ILogger<MonthlyBillingHostedService> logger) : BackgroundService
{
    private readonly BillingSchedulerOptions _options = schedulerOptions.Value;
    private readonly SemaphoreSlim _executionLock = new(1, 1);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_options.Enabled || !_options.EnableMonthlyGeneration)
        {
            logger.LogInformation(
                "MonthlyBillingHostedService is disabled (BillingScheduler:Enabled={Enabled}, EnableMonthlyGeneration={EnableMonthly}).",
                _options.Enabled,
                _options.EnableMonthlyGeneration);
            return;
        }

        var interval = TimeSpan.FromMinutes(_options.CheckIntervalMinutes);
        using var timer = new PeriodicTimer(interval);

        logger.LogInformation(
            "Started MonthlyBillingHostedService (CheckIntervalMinutes={CheckIntervalMinutes}, EnableMissedScheduleCatchUp={CatchUp}, GenerationBatchSize={BatchSize}).",
            _options.CheckIntervalMinutes,
            _options.EnableMissedScheduleCatchUp,
            _options.GenerationBatchSize);

        await RunCheckOnceAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }

                await RunCheckOnceAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public async Task<GenerateBillsResponse?> RunCheckOnceAsync(CancellationToken cancellationToken = default)
    {
        if (!await _executionLock.WaitAsync(0, cancellationToken))
        {
            logger.LogDebug("Skipping overlapping monthly billing check.");
            return null;
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(TimeSpan.FromSeconds(_options.OperationTimeoutSeconds));
            var opToken = timeoutCts.Token;

            await using var scope = scopeFactory.CreateAsyncScope();
            var snapshotProvider = scope.ServiceProvider.GetRequiredService<ITariffSnapshotProvider>();
            var billingService = scope.ServiceProvider.GetRequiredService<IBillingService>();

            var (_, _, timeZoneId) = await snapshotProvider.GetActiveBillingContextAsync(opToken);
            var businessTimeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(timeZoneId);
            var utcNow = timeProvider.GetUtcNow().UtcDateTime;
            var businessDate = BillingPeriodHelper.ToBusinessDate(utcNow, businessTimeZone);

            if (!_options.EnableMissedScheduleCatchUp && businessDate.Day != 1)
            {
                logger.LogDebug(
                    "Skipping monthly billing check on {BusinessDate} (day != 1 and EnableMissedScheduleCatchUp=false).",
                    businessDate);
                return null;
            }

            var targetBillingMonth = BillingPeriodHelper.GetDefaultPrecedingBillingMonth(utcNow, businessTimeZone);
            var billingMonthText = targetBillingMonth.ToString("yyyy-MM");

            var response = await billingService.GenerateMonthlyBillsAsync(
                new GenerateBillsRequest(billingMonthText, MeterIds: null, DryRun: false),
                actorUserId: null,
                cancellationToken: opToken);

            if (response.GeneratedCount > 0 || businessDate.Day == 1)
            {
                logger.LogInformation(
                    "Automatic monthly billing check completed for {BillingMonth} (TariffMode={TariffMode}): Generated={GeneratedCount}, Skipped={SkippedCount}.",
                    response.BillingMonth,
                    response.TariffMode,
                    response.GeneratedCount,
                    response.SkippedCount);
            }

            return response;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Graceful shutdown.
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Unhandled exception during scheduled monthly billing check.");
            return null;
        }
        finally
        {
            _executionLock.Release();
        }
    }
}
