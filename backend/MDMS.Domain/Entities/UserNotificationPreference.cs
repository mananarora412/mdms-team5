namespace MDMS.Domain.Entities;

public partial class UserNotificationPreference
{
    public int PreferenceId { get; set; }

    public int UserId { get; set; }

    public bool EmailNotifications { get; set; } = true;

    public bool Smsnotifications { get; set; }

    public string? PreferredTheme { get; set; }

    public string? PreferredLanguage { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public virtual User User { get; set; } = null!;
}
