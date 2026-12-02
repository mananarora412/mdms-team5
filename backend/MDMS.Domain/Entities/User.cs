namespace MDMS.Domain.Entities;

public partial class User
{
    public int UserId { get; set; }

    public int? ZoneId { get; set; }

    public string FullName { get; set; } = null!;

    public string Email { get; set; } = null!;

    public string? Phone { get; set; }

    public string Role { get; set; } = null!;

    public string Status { get; set; } = null!;

    public DateTime? CreatedAt { get; set; }

    public virtual ICollection<AuditLog> AuditLogs { get; set; } = new List<AuditLog>();

    public virtual ICollection<Bill> Bills { get; set; } = new List<Bill>();

    public virtual ICollection<Meter> Meters { get; set; } = new List<Meter>();

    public virtual ICollection<Notification> Notifications { get; set; } = new List<Notification>();

    public virtual UserNotificationPreference? NotificationPreference { get; set; }

    public virtual ICollection<UserStatusHistory> StatusHistories { get; set; } = new List<UserStatusHistory>();

    public virtual Zone? Zone { get; set; }

    public virtual ICollection<Zone> Zones { get; set; } = new List<Zone>();
}
