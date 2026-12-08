namespace MDMS.Domain.Entities;

public partial class NotificationDelivery
{
    public long DeliveryId { get; set; }

    public int? NotificationId { get; set; }

    public string EventId { get; set; } = null!;

    public int RecipientUserId { get; set; }

    public string NotificationType { get; set; } = null!;

    public string Channel { get; set; } = null!;

    public string Status { get; set; } = null!;

    public string? ProviderMessageId { get; set; }

    public int AttemptCount { get; set; }

    public DateTime? NextAttemptAtUtc { get; set; }

    public DateTime? ClaimedAtUtc { get; set; }

    public DateTime? LastAttemptAtUtc { get; set; }

    public DateTime? ProviderAcceptedAtUtc { get; set; }

    public DateTime? ConfirmedDeliveredAtUtc { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public virtual Notification? Notification { get; set; }

    public virtual User RecipientUser { get; set; } = null!;
}
