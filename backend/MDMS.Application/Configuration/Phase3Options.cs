using MDMS.Application.DTOs;

namespace MDMS.Application.Configuration;

public sealed class RabbitMqOptions
{
    public const string SectionName = "RabbitMq";

    public string HostName { get; set; } = "localhost";
    public int Port { get; set; } = 5672;
    public string VirtualHost { get; set; } = "/";
    public string UserName { get; set; } = "guest";
    public string Password { get; set; } = string.Empty;
    public string ExchangeName { get; set; } = "mdms.commands";
    public string QueueName { get; set; } = "mdms.meter-commands";
    public string RoutingKey { get; set; } = "meter.command";
    public ushort PrefetchCount { get; set; } = 10;
    public bool AutomaticRecoveryEnabled { get; set; } = true;
    public int NetworkRecoveryIntervalSeconds { get; set; } = 10;
    public int ConnectionTimeoutSeconds { get; set; } = 15;
    public int PublishTimeoutSeconds { get; set; } = 10;
    public int ConnectRetryAttempts { get; set; } = 5;
    public int ConnectRetryBaseDelayMs { get; set; } = 500;

    public static bool TryValidate(RabbitMqOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.HostName))
        {
            error = "RabbitMq:HostName must be configured.";
            return false;
        }

        if (options.Port is < 1 or > 65535)
        {
            error = "RabbitMq:Port must be between 1 and 65535.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.VirtualHost))
        {
            error = "RabbitMq:VirtualHost must be configured.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.UserName))
        {
            error = "RabbitMq:UserName must be configured.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(options.ExchangeName) ||
            string.IsNullOrWhiteSpace(options.QueueName) ||
            string.IsNullOrWhiteSpace(options.RoutingKey))
        {
            error = "RabbitMq:ExchangeName, RabbitMq:QueueName, and RabbitMq:RoutingKey must be configured.";
            return false;
        }

        if (options.PrefetchCount < 1)
        {
            error = "RabbitMq:PrefetchCount must be at least 1.";
            return false;
        }

        if (options.NetworkRecoveryIntervalSeconds < 1 ||
            options.ConnectionTimeoutSeconds < 1 ||
            options.PublishTimeoutSeconds < 1)
        {
            error = "RabbitMq timeout and recovery intervals must be at least 1 second.";
            return false;
        }

        if (options.ConnectRetryAttempts < 1 || options.ConnectRetryBaseDelayMs < 50)
        {
            error = "RabbitMq:ConnectRetryAttempts must be >= 1 and ConnectRetryBaseDelayMs >= 50.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    public bool EnableCommandConsumer { get; set; } = false;
    public bool EnableCommandRecovery { get; set; } = true;
    public int MaxCommandAttempts { get; set; } = 3;
    public int StaleClaimTimeoutSeconds { get; set; } = 120;
    public int StaleQueuedThresholdSeconds { get; set; } = 60;
    public int PendingPublishGraceSeconds { get; set; } = 5;
    public int PendingPublishRecoveryIntervalSeconds { get; set; } = 30;
    public int RecoveryBatchSize { get; set; } = 50;
    public int CommandRetryDelayMs { get; set; } = 500;
    public int CommandExecutionTimeoutSeconds { get; set; } = 30;
    public int ShutdownTimeoutSeconds { get; set; } = 30;

    public static bool TryValidate(WorkerOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.MaxCommandAttempts < 1)
        {
            error = "Worker:MaxCommandAttempts must be at least 1.";
            return false;
        }

        if (options.StaleClaimTimeoutSeconds < 10)
        {
            error = "Worker:StaleClaimTimeoutSeconds must be at least 10 seconds.";
            return false;
        }

        if (options.StaleQueuedThresholdSeconds < 10)
        {
            error = "Worker:StaleQueuedThresholdSeconds must be at least 10 seconds.";
            return false;
        }

        if (options.PendingPublishGraceSeconds < 1)
        {
            error = "Worker:PendingPublishGraceSeconds must be at least 1 second.";
            return false;
        }

        if (options.PendingPublishRecoveryIntervalSeconds < 5)
        {
            error = "Worker:PendingPublishRecoveryIntervalSeconds must be at least 5 seconds.";
            return false;
        }

        if (options.RecoveryBatchSize is < 1 or > 500)
        {
            error = "Worker:RecoveryBatchSize must be between 1 and 500.";
            return false;
        }

        if (options.CommandRetryDelayMs < 0)
        {
            error = "Worker:CommandRetryDelayMs cannot be negative.";
            return false;
        }

        if (options.CommandExecutionTimeoutSeconds < 1)
        {
            error = "Worker:CommandExecutionTimeoutSeconds must be at least 1 second.";
            return false;
        }

        if (options.ShutdownTimeoutSeconds < 1)
        {
            error = "Worker:ShutdownTimeoutSeconds must be at least 1 second.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class BulkCommandOptions
{
    public const string SectionName = "BulkCommands";

    public int MaxBatchSize { get; set; } = 200;
    public int SimulatedPingLatencyMinMs { get; set; } = 15;
    public int SimulatedPingLatencyMaxMs { get; set; } = 85;
    public int[] SimulatedUnreachableMeterIds { get; set; } = [];

    public static bool TryValidate(BulkCommandOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.MaxBatchSize is < 1 or > 1000)
        {
            error = "BulkCommands:MaxBatchSize must be between 1 and 1000.";
            return false;
        }

        if (options.SimulatedPingLatencyMinMs < 0 || options.SimulatedPingLatencyMaxMs < options.SimulatedPingLatencyMinMs)
        {
            error = "BulkCommands:SimulatedPingLatencyMinMs and SimulatedPingLatencyMaxMs must be non-negative with Max >= Min.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class SimulatorOptions
{
    public const string SectionName = "Simulator";

    public bool Enabled { get; set; } = false;
    public int IntervalSeconds { get; set; } = 20;
    public int MaxMetersPerCycle { get; set; } = 10;
    public MeterSelectionStrategy MeterSelectionStrategy { get; set; } = MeterSelectionStrategy.RoundRobin;
    public int BatchSize { get; set; } = 10;
    public bool EnableSpikes { get; set; } = true;
    public bool EnableGaps { get; set; } = true;
    public decimal RandomVariationPercent { get; set; } = 0.15m;
    public double SpikeProbability { get; set; } = 0.03;
    public decimal SpikeMultiplierMin { get; set; } = 2.5m;
    public decimal SpikeMultiplierMax { get; set; } = 4.0m;
    public double GapProbability { get; set; } = 0.05;
    public int MaxElapsedGapSeconds { get; set; } = 300;
    public int MaxConcurrency { get; set; } = 4;
    public int? ExpectedReportingIntervalSecondsOverride { get; set; }

    public int EffectiveMaxMetersPerCycle => Math.Min(MaxMetersPerCycle, BatchSize);

    public static bool TryValidate(SimulatorOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.IntervalSeconds is < 10 or > 30)
        {
            error = "Simulator:IntervalSeconds must be between 10 and 30 seconds.";
            return false;
        }

        if (options.MaxMetersPerCycle is < 1 or > 100)
        {
            error = "Simulator:MaxMetersPerCycle must be between 1 and 100.";
            return false;
        }

        if (options.BatchSize is < 1 or > 100)
        {
            error = "Simulator:BatchSize must be between 1 and 100.";
            return false;
        }

        if (options.RandomVariationPercent is < 0m or > 0.50m)
        {
            error = "Simulator:RandomVariationPercent must be between 0 and 0.50.";
            return false;
        }

        if (options.SpikeProbability is < 0.0 or > 1.0)
        {
            error = "Simulator:SpikeProbability must be between 0.0 and 1.0.";
            return false;
        }

        if (options.SpikeMultiplierMin < 1.0m || options.SpikeMultiplierMax < options.SpikeMultiplierMin)
        {
            error = "Simulator:SpikeMultiplierMin must be >= 1.0 and SpikeMultiplierMax >= SpikeMultiplierMin.";
            return false;
        }

        if (options.GapProbability is < 0.0 or > 1.0)
        {
            error = "Simulator:GapProbability must be between 0.0 and 1.0.";
            return false;
        }

        if (options.MaxElapsedGapSeconds is < 10 or > 3600)
        {
            error = "Simulator:MaxElapsedGapSeconds must be between 10 and 3600.";
            return false;
        }

        if (options.MaxConcurrency is < 1 or > 16)
        {
            error = "Simulator:MaxConcurrency must be between 1 and 16.";
            return false;
        }

        if (options.ExpectedReportingIntervalSecondsOverride is <= 0)
        {
            error = "Simulator:ExpectedReportingIntervalSecondsOverride must be positive when configured.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class BillingSchedulerOptions
{
    public const string SectionName = "BillingScheduler";

    public bool Enabled { get; set; } = false;
    public int CheckIntervalMinutes { get; set; } = 60;
    public bool EnableMonthlyGeneration { get; set; } = true;
    public bool EnableMissedScheduleCatchUp { get; set; } = true;
    public bool EnableOverdueProcessing { get; set; } = true;
    public int OverdueCheckIntervalMinutes { get; set; } = 60;
    public int GenerationBatchSize { get; set; } = 50;
    public int OverdueBatchSize { get; set; } = 100;
    public int OperationTimeoutSeconds { get; set; } = 120;

    public static bool TryValidate(BillingSchedulerOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.CheckIntervalMinutes is < 1 or > 1440)
        {
            error = "BillingScheduler:CheckIntervalMinutes must be between 1 and 1440.";
            return false;
        }

        if (options.OverdueCheckIntervalMinutes is < 1 or > 1440)
        {
            error = "BillingScheduler:OverdueCheckIntervalMinutes must be between 1 and 1440.";
            return false;
        }

        if (options.GenerationBatchSize is < 1 or > 500)
        {
            error = "BillingScheduler:GenerationBatchSize must be between 1 and 500.";
            return false;
        }

        if (options.OverdueBatchSize is < 1 or > 1000)
        {
            error = "BillingScheduler:OverdueBatchSize must be between 1 and 1000.";
            return false;
        }

        if (options.OperationTimeoutSeconds is < 5 or > 3600)
        {
            error = "BillingScheduler:OperationTimeoutSeconds must be between 5 and 3600.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class AlertSchedulerOptions
{
    public const string SectionName = "AlertScheduler";

    public bool Enabled { get; set; } = true;
    public int CheckIntervalMinutes { get; set; } = 15;
    public int OperationTimeoutSeconds { get; set; } = 120;

    public static bool TryValidate(AlertSchedulerOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.CheckIntervalMinutes is < 1 or > 1440)
        {
            error = "AlertScheduler:CheckIntervalMinutes must be between 1 and 1440.";
            return false;
        }

        if (options.OperationTimeoutSeconds is < 5 or > 3600)
        {
            error = "AlertScheduler:OperationTimeoutSeconds must be between 5 and 3600.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class BusinessEventOptions
{
    public const string SectionName = "BusinessEvents";

    public bool Enabled { get; set; } = true;
    public int PollIntervalSeconds { get; set; } = 10;
    public int BatchSize { get; set; } = 20;
    public int MaxAttempts { get; set; } = 5;
    public int LeaseSeconds { get; set; } = 60;
    public int OperationTimeoutSeconds { get; set; } = 60;

    public static bool TryValidate(BusinessEventOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.PollIntervalSeconds is < 1 or > 3600)
        {
            error = "BusinessEvents:PollIntervalSeconds must be between 1 and 3600.";
            return false;
        }

        if (options.BatchSize is < 1 or > 500)
        {
            error = "BusinessEvents:BatchSize must be between 1 and 500.";
            return false;
        }

        if (options.MaxAttempts is < 1 or > 20)
        {
            error = "BusinessEvents:MaxAttempts must be between 1 and 20.";
            return false;
        }

        if (options.LeaseSeconds is < 10 or > 3600)
        {
            error = "BusinessEvents:LeaseSeconds must be between 10 and 3600.";
            return false;
        }

        if (options.OperationTimeoutSeconds is < 5 or > 3600)
        {
            error = "BusinessEvents:OperationTimeoutSeconds must be between 5 and 3600.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class PaymentOptions
{
    public const string SectionName = "Payments";

    public bool EnableMockProvider { get; set; } = true;
    public bool AllowMockInProduction { get; set; } = false;
    public bool EnableRazorpay { get; set; } = false;
    public int OrderExpiryMinutes { get; set; } = 30;

    public static bool TryValidate(PaymentOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.OrderExpiryMinutes is < 1 or > 1440)
        {
            error = "Payments:OrderExpiryMinutes must be between 1 and 1440.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    public string KeyId { get; set; } = string.Empty;
    public string KeySecret { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
    public string BaseUrl { get; set; } = "https://api.razorpay.com/v1/";
    public int RequestTimeoutSeconds { get; set; } = 15;

    public static bool TryValidate(RazorpayOptions options, bool razorpayEnabled, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.RequestTimeoutSeconds is < 5 or > 60)
        {
            error = "Razorpay:RequestTimeoutSeconds must be between 5 and 60.";
            return false;
        }

        if (!Uri.TryCreate(options.BaseUrl, UriKind.Absolute, out var baseUri) ||
            (baseUri.Scheme != Uri.UriSchemeHttps && baseUri.Scheme != Uri.UriSchemeHttp))
        {
            error = "Razorpay:BaseUrl must be a valid HTTP or HTTPS URI.";
            return false;
        }

        if (razorpayEnabled)
        {
            if (string.IsNullOrWhiteSpace(options.KeyId))
            {
                error = "Razorpay:KeyId must be configured when Payments:EnableRazorpay is true.";
                return false;
            }

            if (!options.KeyId.Trim().StartsWith("rzp_test_", StringComparison.Ordinal))
            {
                error = "Razorpay:KeyId must be a Test Mode key starting with 'rzp_test_'. Live-mode keys are prohibited.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(options.KeySecret))
            {
                error = "Razorpay:KeySecret must be configured when Payments:EnableRazorpay is true.";
                return false;
            }
        }

        error = string.Empty;
        return true;
    }
}

public sealed class PaymentReconciliationOptions
{
    public const string SectionName = "PaymentReconciliation";

    public bool Enabled { get; set; } = false;
    public int IntervalSeconds { get; set; } = 120;
    public int BatchSize { get; set; } = 50;
    public int OperationTimeoutSeconds { get; set; } = 60;
    public int ProviderRetryCount { get; set; } = 2;
    public int ProviderRetryDelayMs { get; set; } = 250;
    public int ExpiredOrderLookbackHours { get; set; } = 48;

    public static bool TryValidate(PaymentReconciliationOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.IntervalSeconds is < 10 or > 86400)
        {
            error = "PaymentReconciliation:IntervalSeconds must be between 10 and 86400.";
            return false;
        }

        if (options.BatchSize is < 1 or > 500)
        {
            error = "PaymentReconciliation:BatchSize must be between 1 and 500.";
            return false;
        }

        if (options.OperationTimeoutSeconds is < 5 or > 3600)
        {
            error = "PaymentReconciliation:OperationTimeoutSeconds must be between 5 and 3600.";
            return false;
        }

        if (options.ProviderRetryCount is < 0 or > 5)
        {
            error = "PaymentReconciliation:ProviderRetryCount must be between 0 and 5.";
            return false;
        }

        if (options.ProviderRetryDelayMs is < 0 or > 5000)
        {
            error = "PaymentReconciliation:ProviderRetryDelayMs must be between 0 and 5000.";
            return false;
        }

        if (options.ExpiredOrderLookbackHours is < 1 or > 720)
        {
            error = "PaymentReconciliation:ExpiredOrderLookbackHours must be between 1 and 720.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public static class SmsProviders
{
    public const string Simulated = "Simulated";
}

public sealed class SmsOptions
{
    public const string SectionName = "Sms";
    public const int MaxMessageLength = 1000;

    public string Provider { get; set; } = SmsProviders.Simulated;
    public string ApiKey { get; set; } = string.Empty;
    public string SenderId { get; set; } = string.Empty;
    public string DefaultCountryCode { get; set; } = "+91";
    public int RequestTimeoutSeconds { get; set; } = 15;

    public static bool TryValidate(SmsOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (string.IsNullOrWhiteSpace(options.Provider))
        {
            error = "Sms:Provider is required.";
            return false;
        }

        if (!string.Equals(options.Provider.Trim(), SmsProviders.Simulated, StringComparison.OrdinalIgnoreCase))
        {
            error = $"Sms:Provider '{options.Provider}' is not supported in this build. Use '{SmsProviders.Simulated}'.";
            return false;
        }

        if (!string.Equals(options.DefaultCountryCode?.Trim(), "+91", StringComparison.Ordinal))
        {
            error = "Sms:DefaultCountryCode must be '+91'.";
            return false;
        }

        if (options.RequestTimeoutSeconds is < 5 or > 60)
        {
            error = "Sms:RequestTimeoutSeconds must be between 5 and 60.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class NotificationDeliveryOptions
{
    public const string SectionName = "NotificationDelivery";

    public bool Enabled { get; set; } = true;
    public int MaxAttempts { get; set; } = 3;
    public int RetryIntervalSeconds { get; set; } = 60;
    public int ReminderScanIntervalMinutes { get; set; } = 60;
    public int DueReminderDaysBefore { get; set; } = 3;
    public int BatchSize { get; set; } = 50;
    public int OperationTimeoutSeconds { get; set; } = 60;

    public static bool TryValidate(NotificationDeliveryOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.MaxAttempts is < 1 or > 20)
        {
            error = "NotificationDelivery:MaxAttempts must be between 1 and 20.";
            return false;
        }

        if (options.RetryIntervalSeconds is < 5 or > 86400)
        {
            error = "NotificationDelivery:RetryIntervalSeconds must be between 5 and 86400.";
            return false;
        }

        if (options.ReminderScanIntervalMinutes is < 1 or > 1440)
        {
            error = "NotificationDelivery:ReminderScanIntervalMinutes must be between 1 and 1440.";
            return false;
        }

        if (options.DueReminderDaysBefore is < 0 or > 30)
        {
            error = "NotificationDelivery:DueReminderDaysBefore must be between 0 and 30.";
            return false;
        }

        if (options.BatchSize is < 1 or > 500)
        {
            error = "NotificationDelivery:BatchSize must be between 1 and 500.";
            return false;
        }

        if (options.OperationTimeoutSeconds is < 5 or > 3600)
        {
            error = "NotificationDelivery:OperationTimeoutSeconds must be between 5 and 3600.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public sealed class InternalRealtimeOptions
{
    public const string SectionName = "InternalRealtime";
    public const string HeaderName = "X-MDMS-Internal-Key";

    public bool Enabled { get; set; } = true;
    public string ApiBaseUrl { get; set; } = "http://localhost:5175";
    public string InternalApiKey { get; set; } = string.Empty;
    public int RequestTimeoutSeconds { get; set; } = 5;

    public static bool TryValidate(InternalRealtimeOptions options, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(options.ApiBaseUrl) ||
            !Uri.TryCreate(options.ApiBaseUrl, UriKind.Absolute, out var uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            errorMessage = "InternalRealtime:ApiBaseUrl must be a valid HTTP or HTTPS absolute URI.";
            return false;
        }

        if (options.RequestTimeoutSeconds < 1 || options.RequestTimeoutSeconds > 60)
        {
            errorMessage = "InternalRealtime:RequestTimeoutSeconds must be between 1 and 60.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }
}

public sealed class SignalROptions
{
    public const string SectionName = "SignalR";

    public string HubPath { get; set; } = "/hubs/mdms";
    public int PollingFallbackIntervalSeconds { get; set; } = 10;

    public static bool TryValidate(SignalROptions options, out string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(options.HubPath) || !options.HubPath.StartsWith('/'))
        {
            errorMessage = "SignalR:HubPath must be a non-empty relative path starting with '/'.";
            return false;
        }

        if (options.PollingFallbackIntervalSeconds < 1 || options.PollingFallbackIntervalSeconds > 300)
        {
            errorMessage = "SignalR:PollingFallbackIntervalSeconds must be between 1 and 300.";
            return false;
        }

        errorMessage = string.Empty;
        return true;
    }
}

public sealed class RetentionSchedulerOptions
{
    public const string SectionName = "RetentionScheduler";

    public bool Enabled { get; set; } = false;
    /// <summary>Must be explicitly enabled after M10 retention-boundary sign-off.</summary>
    public bool DestructiveCleanupApproved { get; set; } = false;
    public int CheckIntervalHours { get; set; } = 24;
    public int BatchSize { get; set; } = 500;

    public static bool TryValidate(RetentionSchedulerOptions options, out string error)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (options.CheckIntervalHours is < 1 or > 720)
        {
            error = "RetentionScheduler:CheckIntervalHours must be between 1 and 720.";
            return false;
        }

        if (options.BatchSize is < 1 or > 5000)
        {
            error = "RetentionScheduler:BatchSize must be between 1 and 5000.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}
