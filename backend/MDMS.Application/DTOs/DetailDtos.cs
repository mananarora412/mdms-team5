namespace MDMS.Application.DTOs;

public sealed record ZoneListItemDto(
    int ZoneId,
    string ZoneName,
    string? Location,
    string? Pincode,
    string? Description,
    string Status,
    DateTime? CreatedAt,
    int? AdminUserId,
    string? AdminName,
    int MeterCount,
    int ActiveMeterCount,
    int CustomerCount);

public sealed record ZoneDetailDto(
    int ZoneId,
    string ZoneName,
    string? Location,
    string? Pincode,
    string? Description,
    string Status,
    DateTime? CreatedAt,
    int? AdminUserId,
    string? AdminName,
    string? AdminEmail,
    int MeterCount,
    int ActiveMeterCount,
    int DeactivatedMeterCount,
    int PendingMeterCount,
    int CustomerCount);

public sealed record UserListItemDto(
    int UserId,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    string Status,
    int? ZoneId,
    string? ZoneName,
    int MeterCount,
    DateTime? CreatedAt);

public sealed record UserDetailDto(
    int UserId,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    string Status,
    int? ZoneId,
    string? ZoneName,
    DateTime? CreatedAt,
    int MeterCount,
    int ActiveMeterCount,
    IReadOnlyList<MeterListItemDto> Meters);

public sealed record MeterListItemDto(
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    int ZoneId,
    string ZoneName,
    string? Address,
    string Status,
    DateOnly? InstalledDate,
    string? TariffCategory,
    decimal? LastReading,
    decimal? Latitude = null,
    decimal? Longitude = null);

public sealed record MeterDetailDto(
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    string OwnerEmail,
    string? OwnerPhone,
    int ZoneId,
    string ZoneName,
    string? Address,
    string Status,
    DateOnly? InstalledDate,
    string? TariffCategory,
    decimal? LastReading,
    DateTime? LastSyncedAt,
    string? LastReadingSource,
    decimal? Latitude = null,
    decimal? Longitude = null);

public sealed record BillListItemDto(
    int BillId,
    int UserId,
    string CustomerName,
    int? ZoneId,
    string? ZoneName,
    DateOnly BillingMonth,
    decimal TotalAmount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    DateTime? CreatedAt,
    decimal TotalConsumptionKwh,
    int BillDayCount,
    int? MeterId = null,
    string? MeterNumber = null,
    string? TariffMode = null,
    decimal? EnergyCharge = null,
    decimal? FixedCharge = null,
    decimal? TaxAmount = null,
    decimal? LateFee = null,
    string? Currency = null);

public sealed record BillDetailDto(
    int BillId,
    int UserId,
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone,
    int? ZoneId,
    string? ZoneName,
    DateOnly BillingMonth,
    decimal TotalAmount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    DateTime? CreatedAt,
    decimal TotalConsumptionKwh,
    string Currency,
    IReadOnlyList<string> MeterNumbers,
    IReadOnlyList<BillDayDto> BillDays,
    int? MeterId = null,
    string? MeterNumber = null,
    DateOnly? BillingPeriodStart = null,
    DateOnly? BillingPeriodEnd = null,
    string? TariffMode = null,
    string? TariffSnapshotJson = null,
    decimal? EnergyCharge = null,
    decimal? FixedCharge = null,
    decimal? TaxAmount = null,
    decimal? LateFee = null,
    DateTime? GeneratedAtUtc = null,
    DateTime? LateFeeAppliedAtUtc = null);

public sealed record MeterReadingListItemDto(
    long ReadingId,
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    int ZoneId,
    string ZoneName,
    DateTime ReadingTime,
    decimal ReadingValue,
    decimal? Consumption,
    string? Source,
    string? Notes);

public sealed record AlertListItemDto(
    int AlertId,
    int ZoneId,
    string ZoneName,
    int? MeterId,
    string? MeterNumber,
    string Title,
    string? Description,
    string Severity,
    string Status,
    DateTime? CreatedAt);

public sealed record NotificationListItemDto(
    int NotificationId,
    int UserId,
    string UserName,
    string Title,
    string? Message,
    string? Type,
    bool IsRead,
    DateTime? CreatedAt);

public sealed record AuditLogListItemDto(
    long LogId,
    int? UserId,
    string? UserName,
    string? UserEmail,
    string? UserRole,
    string Action,
    string? Resource,
    string? Status,
    DateTime? Timestamp);

public sealed record ZoneSettingDetailDto(
    int SettingId,
    int ZoneId,
    string ZoneName,
    string ZoneStatus,
    decimal? HighConsumptionThreshold,
    decimal? LowConsumptionThreshold,
    int? AbnormalReadingFrequency,
    int? InactiveMeterDuration,
    bool? EmailNotifications,
    bool? SmsNotifications);

public sealed record UserNotificationPreferenceDto(
    int PreferenceId,
    int UserId,
    string FullName,
    string Email,
    bool EmailNotifications,
    bool SmsNotifications,
    DateTime? UpdatedAt,
    string? PreferredTheme = null,
    string? PreferredLanguage = null);

public sealed record UserUiPreferencesDto(
    int UserId,
    string? PreferredTheme,
    string? PreferredLanguage,
    string EffectiveLanguage,
    string? EnterpriseDefaultLanguage,
    int? AutoLogoutMinutes,
    DateTime? UpdatedAt);
