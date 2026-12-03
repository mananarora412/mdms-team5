namespace MDMS.Domain.Entities;

public partial class Zone
{
    public int ZoneId { get; set; }

    public string ZoneName { get; set; } = null!;

    public string? Location { get; set; }

    public string? Pincode { get; set; }

    public string? Description { get; set; }

    public decimal? Latitude { get; set; }

    public decimal? Longitude { get; set; }

    public string Status { get; set; } = null!;

    public DateTime? CreatedAt { get; set; }

    public int? AdminUserId { get; set; }

    public virtual User? AdminUser { get; set; }

    public virtual ICollection<Alert> Alerts { get; set; } = new List<Alert>();

    public virtual ICollection<User> Users { get; set; } = new List<User>();

    public virtual ZoneSetting? ZoneSetting { get; set; }
}
