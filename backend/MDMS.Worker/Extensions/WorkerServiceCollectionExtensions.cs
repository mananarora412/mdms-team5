using MDMS.Application.Configuration;
using MDMS.Worker.HostedServices;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace MDMS.Worker.Extensions;

public static class WorkerServiceCollectionExtensions
{
    public static IServiceCollection AddMdmsWorkerServices(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var shutdownTimeoutSeconds = configuration.GetValue<int?>("Worker:ShutdownTimeoutSeconds") ?? 30;
        services.Configure<HostOptions>(options =>
        {
            options.ShutdownTimeout = TimeSpan.FromSeconds(Math.Max(1, shutdownTimeoutSeconds));
        });

        // M03/M04: Bulk meter command consumer and PostgreSQL-backed durable recovery
        services.AddHostedService<MeterCommandConsumerHostedService>();
        services.AddHostedService<CommandRecoveryHostedService>();

        // M05: Continuous smart meter reading simulator
        services.AddHostedService<ReadingSimulatorHostedService>();

        // Future Phase 3 scheduled jobs register here using the same BackgroundService + IServiceScopeFactory pattern:
        // - M04: Pending command publish recovery & stale claim recovery
        // - M05: ReadingSimulatorJob
        // - M06: MonthlyBillingJob, OverdueBillJob
        // - A01: InactiveMeterScanJob
        // - A02: RetentionCleanupJob
        // - S01: BusinessEventProcessorJob, NotificationReminderAndRetryJob

        return services;
    }
}
