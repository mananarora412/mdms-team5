using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

internal static class QueryValidationHelper
{
    public static ValidationResult? ValidateAllowlist(string? value, string fieldName, params string[] allowedValues)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        foreach (var allowed in allowedValues)
        {
            if (string.Equals(trimmed, allowed, StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }
        }

        return new ValidationResult(
            $"{fieldName} must be one of: {string.Join(", ", allowedValues)}.",
            [fieldName]);
    }

    public static ValidationResult? ValidateDateRange(DateOnly? from, DateOnly? to)
    {
        if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            return new ValidationResult(
                "'from' date cannot be later than 'to' date.",
                [nameof(from)]);
        }

        return null;
    }
}

public sealed record ZonePagedQuery : PagedQuery
{
    public string? Status { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(Status, nameof(Status), "Active", "Deactivated") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "zoneId", "zoneName", "location", "status", "meterCount", "customerCount", "createdAt") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record UserPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; init; }

    public string? Role { get; init; }

    public string? Status { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(Role, nameof(Role), "EnterpriseAdmin", "ZoneAdmin", "Consumer") is { } roleErr)
            yield return roleErr;

        if (QueryValidationHelper.ValidateAllowlist(Status, nameof(Status), "Active", "Deactivated", "Pending") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "userId", "fullName", "email", "role", "status", "zoneName", "meterCount", "createdAt") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record MeterPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "UserId must be a positive integer.")]
    public int? UserId { get; init; }

    public string? Status { get; init; }

    [StringLength(50, ErrorMessage = "TariffCategory cannot exceed 50 characters.")]
    public string? TariffCategory { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(Status, nameof(Status), "Active", "Deactivated", "Pending") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "meterId", "meterNumber", "ownerName", "zoneName", "status", "tariffCategory", "lastReading", "installedDate") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record BillPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "UserId must be a positive integer.")]
    public int? UserId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "MeterId must be a positive integer.")]
    public int? MeterId { get; init; }

    public string? Status { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(Status, nameof(Status), "Paid", "Pending", "Overdue") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateDateRange(From, To) is { } rangeErr)
            yield return rangeErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "billingMonth", "billId", "totalAmount", "dueDate", "status", "paidOn", "customerName") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record MeterReadingPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "MeterId must be a positive integer.")]
    public int? MeterId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "UserId must be a positive integer.")]
    public int? UserId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; init; }

    [StringLength(50, ErrorMessage = "Source cannot exceed 50 characters.")]
    public string? Source { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateDateRange(From, To) is { } rangeErr)
            yield return rangeErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "readingTime", "readingId", "readingValue", "consumption", "meterNumber") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record AlertPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; init; }

    [Range(1, int.MaxValue, ErrorMessage = "MeterId must be a positive integer.")]
    public int? MeterId { get; init; }

    public string? Severity { get; init; }

    public string? RuleType { get; init; }

    public string? Status { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(Severity, nameof(Severity), "Critical", "Warning", "Info") is { } sevErr)
            yield return sevErr;

        if (QueryValidationHelper.ValidateAllowlist(
                RuleType,
                nameof(RuleType),
                "HighConsumption", "LowConsumption", "AbnormalFrequency", "InactiveMeter", "Manual") is { } ruleTypeErr)
            yield return ruleTypeErr;

        if (QueryValidationHelper.ValidateAllowlist(Status, nameof(Status), "Open", "Acknowledged", "Resolved") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateDateRange(From, To) is { } rangeErr)
            yield return rangeErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "createdAt", "alertId", "severity", "status", "title", "zoneName") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record NotificationPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "UserId must be a positive integer.")]
    public int? UserId { get; init; }

    [StringLength(50, ErrorMessage = "Type cannot exceed 50 characters.")]
    public string? Type { get; init; }

    public bool? IsRead { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateDateRange(From, To) is { } rangeErr)
            yield return rangeErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "createdAt", "notificationId", "title", "type", "isRead") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record AuditLogPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "UserId must be a positive integer.")]
    public int? UserId { get; init; }

    [StringLength(50, ErrorMessage = "Status cannot exceed 50 characters.")]
    public string? Status { get; init; }

    [StringLength(100, ErrorMessage = "Action cannot exceed 100 characters.")]
    public string? Action { get; init; }

    [StringLength(150, ErrorMessage = "Resource cannot exceed 150 characters.")]
    public string? Resource { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateDateRange(From, To) is { } rangeErr)
            yield return rangeErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "timestamp", "logId", "action", "resource", "status", "userName") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record BillDayPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "BillId must be a positive integer.")]
    public int? BillId { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateDateRange(From, To) is { } rangeErr)
            yield return rangeErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "readingDate", "billDayId", "consumption", "cost") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record ZoneSettingPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; init; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "zoneId", "settingId", "highConsumptionThreshold") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record EnterpriseSettingPagedQuery : PagedQuery
{
    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "settingId", "currency", "timeZone") is { } sortErr)
            yield return sortErr;
    }
}
