namespace MDMS.Domain.Entities;

public partial class RolePermission
{
    public int PermissionId { get; set; }

    public string RoleName { get; set; } = null!;

    public string PermissionKey { get; set; } = null!;

    public bool IsGranted { get; set; }

    public int? UpdatedByUserId { get; set; }

    public DateTime UpdatedAtUtc { get; set; }

    public virtual User? UpdatedByUser { get; set; }
}
