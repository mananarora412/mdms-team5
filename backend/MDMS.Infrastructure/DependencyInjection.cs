using MDMS.Application.Billing;
using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Messaging;
using MDMS.Infrastructure.Persistence;
using MDMS.Infrastructure.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException(
                "Database connection string 'ConnectionStrings:DefaultConnection' is not configured. " +
                "Configure it via .NET User Secrets or the ConnectionStrings__DefaultConnection environment variable.");
        }

        services.AddDbContext<MdmsDbContext>(options =>
            options.UseNpgsql(connectionString));

        services.AddDataProtection();

        services
            .AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
            })
            .AddRoles<IdentityRole<int>>()
            .AddEntityFrameworkStores<MdmsDbContext>()
            .AddDefaultTokenProviders();

        services.Configure<DataProtectionTokenProviderOptions>(options =>
        {
            options.TokenLifespan = TimeSpan.FromHours(24);
        });

        services.AddSingleton(TimeProvider.System);
        services.AddScoped<IAuditWriter, AuditWriter>();
        services.AddScoped<SingleRoleAssignmentService>();
        services.AddScoped<CurrentUserService>();
        services.AddScoped<ICurrentUserService>(sp => sp.GetRequiredService<CurrentUserService>());
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<SmtpEmailService>();
        services.AddScoped<IEmailService>(sp => sp.GetRequiredService<SmtpEmailService>());
        services.AddScoped<INotificationEmailSender>(sp => sp.GetRequiredService<SmtpEmailService>());
        services.AddScoped<ISmsSender, SimulatedSmsSender>();
        services.AddScoped<IAccountProvisioningService, AccountProvisioningService>();
        services.AddScoped<IAuthService, AuthService>();

        services.AddScoped<IAlertReadService, AlertReadService>();
        services.AddScoped<IAlertEvaluator, AlertEvaluator>();
        services.AddScoped<IRetentionService, RetentionService>();
        services.AddScoped<IAnalyticsReadService, AnalyticsReadService>();
        services.AddScoped<IAuditLogReadService, AuditLogReadService>();
        services.AddScoped<IBillReadService, BillReadService>();
        services.AddScoped<IBillDayReadService, BillDayReadService>();
        services.AddScoped<IDashboardReadService, DashboardReadService>();
        services.AddScoped<IEnterpriseSettingReadService, EnterpriseSettingReadService>();
        services.AddScoped<IMeterReadService, MeterReadService>();
        services.AddScoped<IMeterReadingReadService, MeterReadingReadService>();
        services.AddScoped<INotificationReadService, NotificationReadService>();
        services.AddScoped<INotificationDeliveryReadService, NotificationDeliveryReadService>();
        services.AddScoped<IReportReadService, ReportReadService>();
        services.AddScoped<IUserReadService, UserReadService>();
        services.AddScoped<IZoneReadService, ZoneReadService>();
        services.AddScoped<IZoneSettingReadService, ZoneSettingReadService>();

        services.AddScoped<IZoneWriteService, ZoneWriteService>();
        services.AddScoped<IUserWriteService, UserWriteService>();
        services.AddScoped<IMeterWriteService, MeterWriteService>();
        services.AddScoped<IProfileService, ProfileService>();
        services.AddScoped<ISettingsWriteService, SettingsWriteService>();
        services.AddScoped<RolePermissionService>();
        services.AddScoped<IRolePermissionEvaluator>(sp => sp.GetRequiredService<RolePermissionService>());
        services.AddScoped<IRolePermissionManagementService>(sp => sp.GetRequiredService<RolePermissionService>());
        services.AddScoped<INotificationOperationsService, NotificationOperationsService>();
        services.AddScoped<IAlertWriteService, AlertWriteService>();
        services.AddScoped<ICsvImportService, CsvImportService>();
        services.AddScoped<IMeterExportAndBulkService, MeterExportAndBulkService>();
        services.AddScoped<IDocumentExportService, DocumentExportService>();
        services.AddScoped<IMeterCommandService, MeterCommandService>();
        services.AddScoped<IMeterPingSimulator, SimulatedMeterPingSimulator>();
        services.AddScoped<IMeterCommandMessageHandler, MeterCommandMessageHandler>();
        services.AddScoped<ICommandRecoveryService, CommandRecoveryService>();
        services.AddScoped<IMeterReadingIngestor, MeterReadingIngestor>();
        services.AddScoped<IReadingSimulatorService, ReadingSimulatorService>();
        services.AddSingleton<ITariffCalculator, TariffCalculator>();
        services.AddScoped<ITariffSnapshotProvider, TariffSnapshotProvider>();
        services.AddScoped<IBillingConsumptionAggregator, BillingConsumptionAggregator>();
        services.AddScoped<IBusinessEventPublisher, BusinessEventPublisher>();
        services.AddScoped<INotificationDispatcher, NotificationDispatcher>();
        services.AddScoped<IBusinessEventProcessor, BusinessEventProcessor>();
        services.AddScoped<IDueReminderScanner, DueReminderScanner>();
        services.AddScoped<IBillingService, BillingService>();
        services.AddScoped<IPaymentGateway, MockPaymentGateway>();
        services.AddHttpClient<RazorpayPaymentGateway>((sp, client) =>
        {
            var rzp = sp.GetRequiredService<IOptions<RazorpayOptions>>().Value;
            var timeoutSeconds = rzp.RequestTimeoutSeconds is >= 5 and <= 60 ? rzp.RequestTimeoutSeconds : 15;
            client.Timeout = TimeSpan.FromSeconds(timeoutSeconds);
        });
        services.AddScoped<IPaymentGateway>(sp => sp.GetRequiredService<RazorpayPaymentGateway>());
        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IPaymentReadService, PaymentReadService>();
        services.AddScoped<IPaymentReconciliationService, PaymentReconciliationService>();
        services.AddSingleton<SimulatorRoundRobinCursor>();
        services.AddSingleton<ISimulatorRandomSource, DefaultSimulatorRandomSource>();

        services
            .AddOptions<SimulatorOptions>()
            .Bind(configuration.GetSection(SimulatorOptions.SectionName))
            .Validate(
                options => SimulatorOptions.TryValidate(options, out _),
                "Simulator configuration is invalid. Verify IntervalSeconds (10-30), MaxMetersPerCycle (1-100), BatchSize (1-100), probabilities, multipliers, MaxElapsedGapSeconds (10-3600), and MaxConcurrency (1-16).")
            .ValidateOnStart();

        services
            .AddOptions<BillingSchedulerOptions>()
            .Bind(configuration.GetSection(BillingSchedulerOptions.SectionName))
            .Validate(
                options => BillingSchedulerOptions.TryValidate(options, out _),
                "BillingScheduler configuration is invalid. Verify CheckIntervalMinutes (1-1440), OverdueCheckIntervalMinutes (1-1440), GenerationBatchSize (1-500), OverdueBatchSize (1-1000), and OperationTimeoutSeconds (5-3600).")
            .ValidateOnStart();

        services
            .AddOptions<PaymentOptions>()
            .Bind(configuration.GetSection(PaymentOptions.SectionName))
            .Validate(
                options => PaymentOptions.TryValidate(options, out _),
                "Payments configuration is invalid. Verify OrderExpiryMinutes (1-1440).")
            .ValidateOnStart();

        services
            .AddOptions<RazorpayOptions>()
            .Bind(configuration.GetSection(RazorpayOptions.SectionName));

        services
            .AddOptions<RazorpayOptions>()
            .Validate<IOptions<PaymentOptions>>(
                (rzp, pay) => RazorpayOptions.TryValidate(rzp, pay.Value.EnableRazorpay, out _),
                "Razorpay configuration is invalid. When Payments:EnableRazorpay is true, Razorpay:KeyId must start with 'rzp_test_', Razorpay:KeySecret must be configured, BaseUrl must be valid, and RequestTimeoutSeconds must be between 5 and 60.")
            .ValidateOnStart();

        services
            .AddOptions<PaymentReconciliationOptions>()
            .Bind(configuration.GetSection(PaymentReconciliationOptions.SectionName))
            .Validate(
                options => PaymentReconciliationOptions.TryValidate(options, out _),
                "PaymentReconciliation configuration is invalid. Verify IntervalSeconds (10-86400), BatchSize (1-500), OperationTimeoutSeconds (5-3600), ProviderRetryCount (0-5), ProviderRetryDelayMs (0-5000), and ExpiredOrderLookbackHours (1-720).")
            .ValidateOnStart();

        services
            .AddOptions<AlertSchedulerOptions>()
            .Bind(configuration.GetSection(AlertSchedulerOptions.SectionName))
            .Validate(
                options => AlertSchedulerOptions.TryValidate(options, out _),
                "AlertScheduler configuration is invalid. Verify CheckIntervalMinutes (1-1440) and OperationTimeoutSeconds (5-3600).")
            .ValidateOnStart();

        services
            .AddOptions<SmsOptions>()
            .Bind(configuration.GetSection(SmsOptions.SectionName))
            .Validate(
                options => SmsOptions.TryValidate(options, out _),
                "Sms configuration is invalid. Verify Sms:Provider ('Simulated'), Sms:DefaultCountryCode ('+91'), and Sms:RequestTimeoutSeconds (5-60).")
            .ValidateOnStart();

        services
            .AddOptions<SmtpOptions>()
            .Bind(configuration.GetSection(SmtpOptions.SectionName))
            .Validate(
                options => SmtpOptions.TryValidateBaseline(options, out _),
                "Smtp configuration is invalid. Ensure Smtp:Port is between 1 and 65535.")
            .ValidateOnStart();

        services
            .AddOptions<BusinessEventOptions>()
            .Bind(configuration.GetSection(BusinessEventOptions.SectionName))
            .Validate(
                options => BusinessEventOptions.TryValidate(options, out _),
                "BusinessEvents configuration is invalid. Verify PollIntervalSeconds (1-3600), BatchSize (1-500), MaxAttempts (1-20), LeaseSeconds (10-3600), and OperationTimeoutSeconds (5-3600).")
            .ValidateOnStart();

        services
            .AddOptions<NotificationDeliveryOptions>()
            .Bind(configuration.GetSection(NotificationDeliveryOptions.SectionName))
            .Validate(
                options => NotificationDeliveryOptions.TryValidate(options, out _),
                "NotificationDelivery configuration is invalid. Verify MaxAttempts (1-20), RetryIntervalSeconds (5-86400), ReminderScanIntervalMinutes (1-1440), DueReminderDaysBefore (0-30), BatchSize (1-500), and OperationTimeoutSeconds (5-3600).")
            .ValidateOnStart();

        services
            .AddOptions<RetentionSchedulerOptions>()
            .Bind(configuration.GetSection(RetentionSchedulerOptions.SectionName))
            .Validate(
                options => RetentionSchedulerOptions.TryValidate(options, out _),
                "RetentionScheduler configuration is invalid. Verify CheckIntervalHours (1-720) and BatchSize (1-5000).")
            .ValidateOnStart();

        services.AddRabbitMqMessaging(configuration);

        return services;
    }

    public static IServiceCollection AddRabbitMqMessaging(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddOptions<RabbitMqOptions>()
            .Bind(configuration.GetSection(RabbitMqOptions.SectionName))
            .Validate(
                options => RabbitMqOptions.TryValidate(options, out _),
                "RabbitMq configuration is invalid. Verify HostName, Port (1-65535), VirtualHost, UserName, ExchangeName, QueueName, RoutingKey, PrefetchCount, and timeout/retry settings.")
            .ValidateOnStart();

        services
            .AddOptions<WorkerOptions>()
            .Bind(configuration.GetSection(WorkerOptions.SectionName))
            .Validate(
                options => WorkerOptions.TryValidate(options, out _),
                "Worker configuration is invalid. Verify MaxCommandAttempts, StaleClaimTimeoutSeconds, StaleQueuedThresholdSeconds, PendingPublishGraceSeconds, PendingPublishRecoveryIntervalSeconds, RecoveryBatchSize, CommandRetryDelayMs, CommandExecutionTimeoutSeconds, and ShutdownTimeoutSeconds.")
            .ValidateOnStart();

        services
            .AddOptions<BulkCommandOptions>()
            .Bind(configuration.GetSection(BulkCommandOptions.SectionName))
            .Validate(
                options => BulkCommandOptions.TryValidate(options, out _),
                "BulkCommands configuration is invalid. Verify MaxBatchSize and SimulatedPingLatencyMinMs/MaxMs.")
            .ValidateOnStart();

        services.AddSingleton<IRabbitMqConnectionManager>(sp =>
            new RabbitMqConnectionManager(
                sp.GetRequiredService<IOptions<RabbitMqOptions>>(),
                sp.GetRequiredService<ILogger<RabbitMqConnectionManager>>()));

        services.AddSingleton<IRabbitMqTopologyManager, RabbitMqTopologyManager>();
        services.AddSingleton<IBulkCommandPublisher, RabbitMqBulkCommandPublisher>();
        services.AddSingleton<RabbitMqCommandConsumer>();

        return services;
    }
}
