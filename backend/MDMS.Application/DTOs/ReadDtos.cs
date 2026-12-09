namespace MDMS.Application.DTOs;

public sealed record AlertDto(
    int AlertId,
    int ZoneId,
    int? MeterId,
    string Title,
    string? Description,
    string Severity,
    string Status,
    DateTime? CreatedAt,
    string RuleType = "Manual",
    decimal? ObservedValue = null,
    decimal? ThresholdValue = null,
    DateTime? EvaluationWindowStartUtc = null,
    DateTime? EvaluationWindowEndUtc = null,
    int? AcknowledgedByUserId = null,
    DateTime? AcknowledgedAtUtc = null,
    int? ResolvedByUserId = null,
    DateTime? ResolvedAtUtc = null,
    string? ResolutionNote = null,
    string? MeterNumber = null,
    int? OwnerUserId = null,
    string? OwnerName = null);

public sealed record AuditLogDto(
    long LogId,
    int? UserId,
    string Action,
    string? Resource,
    string? Status,
    DateTime? Timestamp);

public sealed record BillDto(
    int BillId,
    int UserId,
    DateOnly BillingMonth,
    decimal TotalAmount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    DateTime? CreatedAt,
    int? MeterId = null,
    string? MeterNumber = null,
    string? TariffMode = null,
    string? Currency = null);

public sealed record BillDayDto(
    int BillDayId,
    int BillId,
    DateOnly ReadingDate,
    decimal MeterReading,
    decimal Consumption,
    decimal Cost);

public sealed record EnterpriseSettingDto(
    int SettingId,
    int? DataRetentionPeriod,
    int? AutoLogoutTimer,
    int? AuditLogRetention,
    string? TimeZone,
    string? DefaultLanguage,
    string? Currency,
    bool? EmailNotifications,
    bool? Smsnotifications,
    string TariffMode = "Slab",
    decimal FixedTariffRate = 5.00m,
    string DateFormat = "dd/MM/yyyy",
    DateTime? LastRetentionRunAtUtc = null,
    string? LastRetentionSummary = null);

public sealed record MeterDto(
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    int ZoneId,
    string? Address,
    string Status,
    DateOnly? InstalledDate,
    string? TariffCategory,
    decimal? LastReading,
    decimal? Latitude = null,
    decimal? Longitude = null);

public sealed record MeterReadingDto(
    long ReadingId,
    int MeterId,
    DateTime ReadingTime,
    decimal ReadingValue,
    decimal? Consumption);

public sealed record NotificationDto(
    int NotificationId,
    int UserId,
    string Title,
    string? Message,
    string? Type,
    bool IsRead,
    DateTime? CreatedAt);

public sealed record UserDto(
    int UserId,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    string Status,
    int? ZoneId,
    DateTime? CreatedAt);

public sealed record ZoneDto(
    int ZoneId,
    string ZoneName,
    string? Location,
    string? Pincode,
    string? Description,
    string Status,
    DateTime? CreatedAt,
    int? AdminUserId);

public sealed record ZoneSettingDto(
    int SettingId,
    int ZoneId,
    decimal? HighConsumptionThreshold,
    decimal? LowConsumptionThreshold,
    int? AbnormalReadingFrequency,
    int? InactiveMeterDuration,
    bool? EmailNotifications,
    bool? Smsnotifications);
