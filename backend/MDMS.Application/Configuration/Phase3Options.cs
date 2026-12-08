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
}

public sealed class WorkerOptions
{
    public const string SectionName = "Worker";

    public int MaxCommandAttempts { get; set; } = 3;
    public int StaleClaimTimeoutSeconds { get; set; } = 120;
    public int PendingPublishRecoveryIntervalSeconds { get; set; } = 30;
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
}

public sealed class BillingSchedulerOptions
{
    public const string SectionName = "BillingScheduler";

    public bool Enabled { get; set; } = true;
    public int CheckIntervalMinutes { get; set; } = 60;
}

public sealed class BusinessEventOptions
{
    public const string SectionName = "BusinessEvents";

    public int PollIntervalSeconds { get; set; } = 10;
    public int BatchSize { get; set; } = 20;
    public int MaxAttempts { get; set; } = 5;
    public int LeaseSeconds { get; set; } = 60;
}

public sealed class PaymentOptions
{
    public const string SectionName = "Payments";

    public bool EnableMockProvider { get; set; } = true;
    public bool EnableRazorpay { get; set; } = false;
    public int OrderExpiryMinutes { get; set; } = 30;
}

public sealed class RazorpayOptions
{
    public const string SectionName = "Razorpay";

    public string KeyId { get; set; } = string.Empty;
    public string KeySecret { get; set; } = string.Empty;
    public string WebhookSecret { get; set; } = string.Empty;
}

public sealed class SmsOptions
{
    public const string SectionName = "Sms";

    public string Provider { get; set; } = "Simulated";
    public string ApiKey { get; set; } = string.Empty;
    public string SenderId { get; set; } = string.Empty;
}

public sealed class NotificationDeliveryOptions
{
    public const string SectionName = "NotificationDelivery";

    public int MaxAttempts { get; set; } = 3;
    public int RetryIntervalSeconds { get; set; } = 60;
    public int DueReminderDaysBefore { get; set; } = 3;
}

public sealed class InternalRealtimeOptions
{
    public const string SectionName = "InternalRealtime";

    public string ApiBaseUrl { get; set; } = "http://localhost:5175";
    public string InternalApiKey { get; set; } = string.Empty;
}

public sealed class SignalROptions
{
    public const string SectionName = "SignalR";

    public string HubPath { get; set; } = "/hubs/mdms";
    public int PollingFallbackIntervalSeconds { get; set; } = 10;
}

public sealed class RetentionSchedulerOptions
{
    public const string SectionName = "RetentionScheduler";

    public bool Enabled { get; set; } = false;
    public int CheckIntervalHours { get; set; } = 24;
    public int BatchSize { get; set; } = 500;
}
