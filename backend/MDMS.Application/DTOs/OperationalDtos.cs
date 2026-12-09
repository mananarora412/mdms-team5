using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

public sealed record UserProfileDto(
    int UserId,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    int? ZoneId,
    string? ZoneName,
    string Status,
    DateTime? CreatedAt,
    DateTime? UpdatedAt,
    IReadOnlyDictionary<string, bool>? EffectivePermissions = null);

public sealed record UpdateProfileRequest(
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(150, ErrorMessage = "Full name cannot exceed 150 characters.")]
    string FullName,
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Email must be a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    string Email,
    [StringLength(15, ErrorMessage = "Phone cannot exceed 15 characters.")]
    string? Phone = null);

public sealed record ChangePasswordRequest(
    [Required(ErrorMessage = "Current password is required.")]
    string CurrentPassword,
    [Required(ErrorMessage = "New password is required.")]
    [StringLength(128, MinimumLength = 8, ErrorMessage = "New password must be at least 8 characters long.")]
    string NewPassword,
    string? ConfirmPassword = null);

public sealed record ChangePasswordResponse(
    string Message,
    string AccessToken,
    string TokenType,
    DateTime ExpiresAtUtc,
    int ExpiresInSeconds,
    AuthUserDto User);

public sealed record UpdateZoneSettingRequest(
    [Range(0.01, 1_000_000, ErrorMessage = "High consumption threshold must be between 0.01 and 1,000,000.")]
    decimal? HighConsumptionThreshold = null,
    [Range(0, 1_000_000, ErrorMessage = "Low consumption threshold must be between 0 and 1,000,000.")]
    decimal? LowConsumptionThreshold = null,
    [Range(1, 1440, ErrorMessage = "Abnormal reading frequency must be between 1 and 1440.")]
    int? AbnormalReadingFrequency = null,
    [Range(1, 3650, ErrorMessage = "Inactive meter duration must be between 1 and 3650 days.")]
    int? InactiveMeterDuration = null,
    bool? EmailNotifications = null,
    bool? SmsNotifications = null);

public sealed record UpdateEnterpriseSettingRequest(
    [Range(1, 3650, ErrorMessage = "Data retention period must be between 1 and 3650 days.")]
    int? DataRetentionPeriod = null,
    [Range(1, 1440, ErrorMessage = "Auto-logout timer must be between 1 and 1440 minutes.")]
    int? AutoLogoutTimer = null,
    [Range(1, 3650, ErrorMessage = "Audit log retention must be between 1 and 3650 days.")]
    int? AuditLogRetention = null,
    [StringLength(100, ErrorMessage = "Time zone cannot exceed 100 characters.")]
    string? TimeZone = null,
    [StringLength(50, ErrorMessage = "Default language cannot exceed 50 characters.")]
    string? DefaultLanguage = null,
    [StringLength(10, ErrorMessage = "Currency cannot exceed 10 characters.")]
    string? Currency = null,
    bool? EmailNotifications = null,
    bool? SmsNotifications = null,
    [StringLength(20, ErrorMessage = "Tariff mode cannot exceed 20 characters.")]
    string? TariffMode = null,
    [Range(0.01, 1000.00, ErrorMessage = "Fixed tariff rate must be between 0.01 and 1000.00.")]
    decimal? FixedTariffRate = null,
    [StringLength(30, ErrorMessage = "Date format cannot exceed 30 characters.")]
    string? DateFormat = null);

public sealed record UnreadCountDto(int UnreadCount);

public sealed record NotificationActionResponse(
    NotificationDto Notification,
    int UnreadCount);

public sealed record MarkAllNotificationsReadResponse(
    int MarkedCount,
    int UnreadCount);

public sealed record UpdateNotificationPreferenceRequest(
    bool EmailNotifications,
    bool SmsNotifications,
    string? PreferredTheme = null,
    string? PreferredLanguage = null);

public sealed record UpdateUserUiPreferencesRequest(
    [StringLength(20, ErrorMessage = "Preferred theme cannot exceed 20 characters.")]
    string? PreferredTheme = null,
    [StringLength(20, ErrorMessage = "Preferred language cannot exceed 20 characters.")]
    string? PreferredLanguage = null);

public sealed record UpdateAlertStatusRequest(
    [Required(ErrorMessage = "Status is required.")]
    string Status,
    [StringLength(300, ErrorMessage = "Notes cannot exceed 300 characters.")]
    string? Notes = null);
