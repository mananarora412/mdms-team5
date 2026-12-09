using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Worker.HostedServices;
using MDMS.Worker.Realtime;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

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

        services
            .AddOptions<InternalRealtimeOptions>()
            .Bind(configuration.GetSection(InternalRealtimeOptions.SectionName))
            .Validate(
                options => InternalRealtimeOptions.TryValidate(options, out _),
                "InternalRealtime configuration is invalid. Ensure InternalRealtime:ApiBaseUrl is a valid HTTP/HTTPS URI and RequestTimeoutSeconds is between 1 and 60.")
            .ValidateOnStart();

        services.AddHttpClient<IRealtimeNotifier, HttpRealtimeNotifier>((sp, client) =>
        {
            var options = sp.GetRequiredService<IOptions<InternalRealtimeOptions>>().Value;
            var baseUri = options.ApiBaseUrl.TrimEnd('/') + "/";
            client.BaseAddress = new Uri(baseUri, UriKind.Absolute);
            client.Timeout = TimeSpan.FromSeconds(Math.Clamp(options.RequestTimeoutSeconds, 1, 60));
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
