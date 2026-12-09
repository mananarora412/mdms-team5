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

        // M06: Scheduled monthly billing and overdue bill processing
        services.AddHostedService<MonthlyBillingHostedService>();
        services.AddHostedService<OverdueBillHostedService>();

        // M07.3: Webhook-independent payment reconciliation
        services.AddHostedService<PaymentReconciliationHostedService>();

        // A01: Completed-day low-consumption and inactive-meter rules
        services.AddHostedService<AlertEvaluationHostedService>();

        // S01: Business event notification dispatch, due-soon reminders, and delivery retries
        services.AddHostedService<BusinessEventProcessorHostedService>();
        services.AddHostedService<NotificationReminderAndRetryHostedService>();

        // Future Phase 3 scheduled jobs register here using the same BackgroundService + IServiceScopeFactory pattern:
        // - A02: RetentionCleanupJob

        return services;
    }
}
