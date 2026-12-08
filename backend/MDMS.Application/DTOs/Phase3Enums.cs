namespace MDMS.Application.DTOs;

public enum TariffMode
{
    Slab = 0,
    Fixed = 1
}

public enum PaymentProvider
{
    Mock = 0,
    Razorpay = 1
}

public enum PaymentStatus
{
    Created = 0,
    PendingVerification = 1,
    CapturedUnapplied = 2,
    Succeeded = 3,
    Failed = 4,
    Cancelled = 5,
    Expired = 6
}

public enum MeterCommandType
{
    PingMeter = 0,
    RequestLatestReading = 1
}

public enum MeterCommandStatus
{
    Pending = 0,
    Queued = 1,
    Processing = 2,
    Succeeded = 3,
    Failed = 4
}

public enum BulkCommandRequestStatus
{
    Pending = 0,
    InProgress = 1,
    Completed = 2,
    CompletedWithErrors = 3,
    Failed = 4
}

public enum AlertRuleType
{
    HighConsumption = 0,
    LowConsumption = 1,
    AbnormalFrequency = 2,
    InactiveMeter = 3,
    Manual = 4
}

public enum NotificationChannel
{
    InApp = 0,
    Email = 1,
    Sms = 2
}

public enum NotificationDeliveryStatus
{
    Pending = 0,
    Processing = 1,
    ProviderAccepted = 2,
    ConfirmedDelivered = 3,
    RetryableFailed = 4,
    TerminalFailed = 5,
    Simulated = 6,
    SuppressedByPreference = 7
}

public enum BusinessEventStatus
{
    Pending = 0,
    Processing = 1,
    Completed = 2,
    Failed = 3
}

public enum MeterSelectionStrategy
{
    RoundRobin = 0,
    Random = 1,
    AllActive = 2
}
