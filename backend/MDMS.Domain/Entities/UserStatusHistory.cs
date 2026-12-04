namespace MDMS.Domain.Entities;

public partial class UserStatusHistory
{
    public int HistoryId { get; set; }

    public int UserId { get; set; }

    public string Status { get; set; } = null!;

    public DateTime EffectiveFrom { get; set; }

    public DateTime? EffectiveTo { get; set; }

    public string? Notes { get; set; }

    public int? ChangedByUserId { get; set; }

    public virtual User? ChangedByUser { get; set; }

    public virtual User User { get; set; } = null!;
}
