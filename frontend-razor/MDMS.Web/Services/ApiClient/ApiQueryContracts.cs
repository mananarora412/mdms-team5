namespace MDMS.Web.Services.ApiClient;

public abstract record PagedApiQuery
{
    public int Page { get; init; } = 1;

    public int PageSize { get; init; } = 10;

    public string? Search { get; init; }

    public string? SortBy { get; init; }

    public string? SortDir { get; init; }
}

public sealed record ZonePagedApiQuery : PagedApiQuery
{
    public string? Status { get; init; }
}

public sealed record UserPagedApiQuery : PagedApiQuery
{
    public int? ZoneId { get; init; }

    public string? Role { get; init; }

    public string? Status { get; init; }
}

public sealed record MeterPagedApiQuery : PagedApiQuery
{
    public int? ZoneId { get; init; }

    public int? UserId { get; init; }

    public string? Status { get; init; }

    public string? TariffCategory { get; init; }
}

public sealed record BillPagedApiQuery : PagedApiQuery
{
    public int? UserId { get; init; }

    public int? ZoneId { get; init; }

    public string? Status { get; init; }

    public int? MeterId { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}

public sealed record MeterReadingPagedApiQuery : PagedApiQuery
{
    public int? MeterId { get; init; }

    public int? UserId { get; init; }

    public int? ZoneId { get; init; }

    public string? Source { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}

public sealed record AlertPagedApiQuery : PagedApiQuery
{
    public int? ZoneId { get; init; }

    public int? MeterId { get; init; }

    public string? Severity { get; init; }

    public string? RuleType { get; init; }

    public string? Status { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}

public sealed record NotificationPagedApiQuery : PagedApiQuery
{
    public int? UserId { get; init; }

    public string? Type { get; init; }

    public bool? IsRead { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}

public sealed record NotificationDeliveryPagedApiQuery : PagedApiQuery
{
    public int? UserId { get; init; }

    public string? NotificationType { get; init; }

    public string? Channel { get; init; }

    public string? Status { get; init; }
}

public sealed record AuditLogPagedApiQuery : PagedApiQuery
{
    public int? UserId { get; init; }

    public string? Status { get; init; }

    public string? Action { get; init; }

    public string? Resource { get; init; }

    public DateOnly? From { get; init; }

    public DateOnly? To { get; init; }
}

public sealed record BulkMeterCommandPagedApiQuery : PagedApiQuery
{
    public string? CommandType { get; init; }
    public string? Status { get; init; }
    public int? ZoneId { get; init; }
}

public sealed record MeterCommandPagedApiQuery : PagedApiQuery
{
    public string? Status { get; init; }
}

public sealed record PaymentPagedApiQuery : PagedApiQuery
{
    public int? UserId { get; init; }
    public int? ZoneId { get; init; }
    public int? BillId { get; init; }
    public string? Status { get; init; }
    public string? Provider { get; init; }
    public DateOnly? From { get; init; }
    public DateOnly? To { get; init; }
}
