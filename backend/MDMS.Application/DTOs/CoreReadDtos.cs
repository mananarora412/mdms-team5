namespace MDMS.Application.DTOs;

public sealed record ZoneListItemDto(int ZoneId, string ZoneName, string? Location, string? Pincode, string Status, int? AdminUserId, string? AdminName, int CustomerCount, int MeterCount);
public sealed record UserListItemDto(int UserId, string FullName, string Email, string? Phone, string Role, string Status, int? ZoneId, string? ZoneName, int MeterCount, DateTime? CreatedAt);
public sealed record MeterListItemDto(int MeterId, string MeterNumber, int OwnerUserId, string OwnerName, int ZoneId, string ZoneName, string? Address, string Status, DateOnly? InstalledDate, string? TariffCategory, decimal? LastReading);
public sealed record BillListItemDto(int BillId, int UserId, string CustomerName, int? ZoneId, string? ZoneName, DateOnly BillingMonth, decimal TotalAmount, DateOnly DueDate, string Status, DateOnly? PaidOn, DateTime? CreatedAt);
public sealed record BillDetailDto(int BillId, int UserId, string CustomerName, int? ZoneId, string? ZoneName, DateOnly BillingMonth, decimal TotalAmount, DateOnly DueDate, string Status, DateOnly? PaidOn, IReadOnlyList<BillDayDto> BillDays);
public sealed record MeterReadingDetailDto(long ReadingId, int MeterId, string MeterNumber, int OwnerUserId, string OwnerName, int ZoneId, DateTime ReadingTime, decimal ReadingValue, decimal? Consumption, string? Source, string? Notes);
public sealed record AlertListItemDto(int AlertId, int ZoneId, string ZoneName, int? MeterId, string? MeterNumber, string Title, string? Description, string Severity, string Status, DateTime? CreatedAt);
public sealed record AuditLogListItemDto(long LogId, int? UserId, string? UserName, string Action, string? Resource, string? Status, DateTime? Timestamp);
public sealed record UserNotificationPreferenceDto(int PreferenceId, int UserId, bool EmailNotifications, bool Smsnotifications, DateTime? UpdatedAt);

public sealed record CorePagedQuery : PagedQuery, System.ComponentModel.DataAnnotations.IValidatableObject
{
    public int? ZoneId { get; init; }
    public int? UserId { get; init; }
    public int? MeterId { get; init; }
    public int? BillId { get; init; }
    public string? Status { get; init; }
    public string? Severity { get; init; }
    public string? Type { get; init; }
    public string? Role { get; init; }
    public bool? IsRead { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }

    public new IEnumerable<System.ComponentModel.DataAnnotations.ValidationResult> Validate(System.ComponentModel.DataAnnotations.ValidationContext validationContext)
    {
        foreach (var result in base.Validate(validationContext)) yield return result;
        if (From.HasValue && To.HasValue && From.Value > To.Value)
            yield return new System.ComponentModel.DataAnnotations.ValidationResult("From must be on or before To.", [nameof(From), nameof(To)]);
        if (ZoneId is <= 0 || UserId is <= 0 || MeterId is <= 0 || BillId is <= 0)
            yield return new System.ComponentModel.DataAnnotations.ValidationResult("Scope identifiers must be positive.");
        if (!string.IsNullOrWhiteSpace(Status) && !new[] { "Active", "Deactivated", "Pending", "Paid", "Overdue", "Open", "Acknowledged", "Resolved" }.Contains(Status.Trim(), StringComparer.OrdinalIgnoreCase))
            yield return new System.ComponentModel.DataAnnotations.ValidationResult("Status is not a supported value.", [nameof(Status)]);
        if (!string.IsNullOrWhiteSpace(Severity) && !new[] { "Critical", "Warning", "Info" }.Contains(Severity.Trim(), StringComparer.OrdinalIgnoreCase))
            yield return new System.ComponentModel.DataAnnotations.ValidationResult("Severity must be Critical, Warning, or Info.", [nameof(Severity)]);
        if (!string.IsNullOrWhiteSpace(Role) && !new[] { "EnterpriseAdmin", "ZoneAdmin", "Consumer" }.Contains(Role.Trim(), StringComparer.OrdinalIgnoreCase))
            yield return new System.ComponentModel.DataAnnotations.ValidationResult("Role is not a supported value.", [nameof(Role)]);
    }
}
