using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

public sealed record SubmitBulkCommandRequest(
    [Required] string CommandType,
    [Required, MinLength(1), MaxLength(200)] IReadOnlyList<int> MeterIds,
    [StringLength(100)] string? IdempotencyKey = null);

public sealed record BulkCommandSubmissionResponse(
    long RequestId,
    Guid CorrelationId,
    string CommandType,
    int TotalCount,
    string Status,
    DateTime CreatedAtUtc);

public sealed record BulkCommandRequestDto(
    long RequestId,
    Guid CorrelationId,
    int RequestedByUserId,
    string RequestedByName,
    string RequestedByRole,
    int? ScopeZoneId,
    string CommandType,
    int TotalCount,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record BulkCommandSummaryDto(
    long RequestId,
    Guid CorrelationId,
    string CommandType,
    string Status,
    int TotalCount,
    int PendingCount,
    int QueuedCount,
    int ProcessingCount,
    int SucceededCount,
    int FailedCount,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record MeterCommandDto(
    long CommandId,
    long RequestId,
    int MeterId,
    string MeterNumber,
    int ZoneId,
    string CommandType,
    string Status,
    int AttemptCount,
    string? ResultSummary,
    string? ResultPayloadJson,
    string? ErrorMessage,
    DateTime? QueuedAtUtc,
    DateTime? ClaimedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record BulkCommandPagedQuery : PagedQuery
{
    public string? CommandType { get; set; }
    public string? Status { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(CommandType, nameof(CommandType), "PingMeter", "RequestLatestReading") is { } cmdErr)
            yield return cmdErr;

        if (QueryValidationHelper.ValidateAllowlist(Status, nameof(Status), "Pending", "InProgress", "Completed", "CompletedWithErrors", "Failed") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "requestId", "createdAtUtc", "completedAtUtc", "commandType", "status", "totalCount", "requestedByName") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record MeterCommandPagedQuery : PagedQuery
{
    public string? Status { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(Status, nameof(Status), "Pending", "Queued", "Processing", "Succeeded", "Failed") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "commandId", "meterId", "meterNumber", "status", "attemptCount", "queuedAtUtc", "claimedAtUtc", "completedAtUtc") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record IngestReadingCommand(
    int MeterId,
    DateTime ReadingTimeUtc,
    decimal? ReadingValue,
    decimal? IntervalConsumption,
    string Source,
    string? Notes = null,
    bool AllowReset = false);

public sealed record ReadingIngestionResult(
    bool Accepted,
    bool DuplicateIgnored,
    long? ReadingId,
    decimal? ResultingReadingValue,
    decimal? IntervalConsumption,
    string? RejectionReason = null);

public sealed record SimulatorCycleResult(
    int ActiveMeterCount,
    int SelectedCount,
    int IngestedCount,
    int DuplicateCount,
    int SkippedGapCount,
    int FailedCount,
    int EffectiveExpectedReportingIntervalSeconds);

public sealed record LiveMeterSyncDto(
    int MeterId,
    string MeterNumber,
    decimal? LastReading,
    DateTime? LastSyncedAtUtc,
    string Status);

public sealed record Phase3EnterprisePolicyDto(
    int SettingId,
    int? DataRetentionPeriod,
    int? AutoLogoutTimer,
    int? AuditLogRetention,
    string? TimeZone,
    string? DefaultLanguage,
    string? Currency,
    bool? EmailNotifications,
    bool? SmsNotifications,
    string TariffMode,
    decimal FixedTariffRate,
    string DateFormat,
    DateTime? LastRetentionRunAtUtc,
    string? LastRetentionSummary);

public sealed record UpdateEnterprisePolicyExtensionsRequest(
    [Required] string TariffMode,
    [Range(0.01, 1000.00)] decimal FixedTariffRate,
    [Required, StringLength(30)] string DateFormat);

public sealed record RolePermissionDto(
    int PermissionId,
    string RoleName,
    string PermissionKey,
    bool IsGranted,
    DateTime UpdatedAtUtc);

public sealed record RolePermissionItemUpdate(
    [Required] string RoleName,
    [Required] string PermissionKey,
    bool IsGranted);

public sealed record UpdateRolePermissionsRequest(
    [Required, MinLength(1)] IReadOnlyList<RolePermissionItemUpdate> Permissions);

public sealed record RolePermissionDefinitionDto(
    string PermissionKey,
    string DisplayName,
    string Description,
    string Category,
    IReadOnlyList<string> SupportedRoles);

public sealed record RolePermissionMatrixItemDto(
    int? PermissionId,
    string RoleName,
    string PermissionKey,
    string DisplayName,
    string Description,
    string Category,
    bool IsGranted,
    bool DefaultGranted,
    bool IsEditable,
    string? ProtectionReason,
    int? UpdatedByUserId,
    DateTime? UpdatedAtUtc);

public sealed record RolePermissionMatrixDto(
    IReadOnlyList<string> Roles,
    IReadOnlyList<RolePermissionDefinitionDto> Catalog,
    IReadOnlyList<RolePermissionMatrixItemDto> Permissions);

public sealed record RetentionPolicySnapshot(
    int? DataRetentionDays,
    int? AuditLogRetentionDays,
    string TimeZoneId,
    DateTime? LastRetentionRunAtUtc,
    string? LastRetentionSummary)
{
    public bool IsDataRetentionConfigured => DataRetentionDays is >= 1 and <= 3650;
    public bool IsAuditLogRetentionConfigured => AuditLogRetentionDays is >= 1 and <= 3650;
}

public sealed record RetentionRunRequest(bool DryRun = true);

public sealed record RetentionRunResultDto(
    bool DryRun,
    int ReadingsAffected,
    int AuditLogsAffected,
    int ReadingsPreservedForBilling,
    DateTime ExecutedAtUtc,
    string Summary,
    DateTime? DataRetentionCutoffUtc = null,
    DateTime? AuditLogRetentionCutoffUtc = null,
    int? DataRetentionDays = null,
    int? AuditLogRetentionDays = null,
    int? ActorUserId = null);

public sealed record NotificationDeliveryDto(
    long DeliveryId,
    int? NotificationId,
    string EventId,
    int RecipientUserId,
    string NotificationType,
    string Channel,
    string Status,
    string? ProviderMessageId,
    int AttemptCount,
    DateTime? ProviderAcceptedAtUtc,
    DateTime? ConfirmedDeliveredAtUtc,
    string? ErrorMessage,
    DateTime CreatedAtUtc);

public sealed record NotificationDeliveryPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "UserId must be a positive integer.")]
    public int? UserId { get; set; }

    [StringLength(50, ErrorMessage = "NotificationType cannot exceed 50 characters.")]
    public string? NotificationType { get; set; }

    public string? Channel { get; set; }

    public string? Status { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(Channel, nameof(Channel), "InApp", "Email", "Sms") is { } channelErr)
            yield return channelErr;

        if (QueryValidationHelper.ValidateAllowlist(
                Status,
                nameof(Status),
                "Pending",
                "Processing",
                "ProviderAccepted",
                "ConfirmedDelivered",
                "RetryableFailed",
                "TerminalFailed",
                "Simulated",
                "SuppressedByPreference") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "deliveryId",
                "createdAtUtc",
                "channel",
                "status",
                "notificationType",
                "attemptCount") is { } sortErr)
            yield return sortErr;
    }
}
