namespace MDMS.Web.Services.ApiClient;

public sealed record ZoneAdminInlineApiRequest(string FullName, string Email, string? Phone = null, string? ClientApp = "razor");
public sealed record CreateZoneApiRequest(string ZoneName, string? Location = null, string? Pincode = null, string? Description = null, decimal? Latitude = null, decimal? Longitude = null, int? AdminUserId = null, ZoneAdminInlineApiRequest? NewAdmin = null);
public sealed record UpdateZoneApiRequest(string ZoneName, string? Location = null, string? Pincode = null, string? Description = null, decimal? Latitude = null, decimal? Longitude = null, int? AdminUserId = null);
public sealed record UpdateStatusApiRequest(string Status, string? Reason = null);
public sealed record UpdateUserApiRequest(string FullName, string? Phone = null, string? Role = null, int? ZoneId = null, DateTime? ExpectedUpdatedAt = null);
public sealed record UpdateProfileApiRequest(string FullName, string Email, string? Phone = null);
public sealed record ChangePasswordApiRequest(string CurrentPassword, string NewPassword, string? ConfirmPassword = null);
public sealed record UpdateNotificationPreferenceApiRequest(bool EmailNotifications, bool SmsNotifications);
public sealed record UserProfileApiResponse(int UserId, string FullName, string Email, string? Phone, string Role, int? ZoneId, string? ZoneName, string Status, DateTime? CreatedAt, DateTime? UpdatedAt);
public sealed record ChangePasswordApiResponse(string Message, string AccessToken, string TokenType, DateTime ExpiresAtUtc, int ExpiresInSeconds, AuthUserApiResponse User);
public sealed record UpdateMeterApiRequest(string MeterNumber, int OwnerUserId, int ZoneId, string? Address = null, DateOnly? InstalledDate = null, string? TariffCategory = null, decimal? LastReading = null, decimal? Latitude = null, decimal? Longitude = null);
public sealed record ZoneMutationApiResponse(ZoneApiResponse Zone, string? AdminEmailDeliveryStatus, string? AdminEmailDeliveryMessage, int AffectedMeterCount);
public sealed record UserMutationApiResponse(UserApiResponse User, string? EmailDeliveryStatus = null, string? EmailDeliveryMessage = null, int AffectedMeterCount = 0);
public sealed record MeterMutationApiResponse(MeterApiResponse Meter);
public sealed record ZoneDeactivationImpactApiResponse(int ZoneId, string ZoneName, string CurrentStatus, int TotalMeters, int ActiveMeters, int PendingMeters, int DeactivatedMeters, int ActiveUsers, int ActiveConsumers);
public sealed record EnterpriseMapSummaryApiResponse(DateOnly? AsOfDate, string? CurrentPeriodLabel, string Unit, IReadOnlyList<EnterpriseZoneMapItemApiResponse> Zones);
public sealed record EnterpriseZoneMapItemApiResponse(int ZoneId, string ZoneName, string? Location, string Status, decimal? Latitude, decimal? Longitude, int UserCount, int CustomerCount, int MeterCount, int ActiveMeterCount, decimal CurrentMonthConsumptionKwh, int CriticalAlertCount, bool HasConsumptionData);

// These records mirror the JSON returned by the backend. They intentionally live
// in the frontend project so MVC remains independent from backend assemblies.
public sealed record ZoneApiResponse(
    int ZoneId,
    string ZoneName,
    string? Location,
    string? Pincode,
    string? Description,
    string Status,
    DateTime? CreatedAt,
    int? AdminUserId);

public sealed record UserApiResponse(
    int UserId,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    string Status,
    int? ZoneId,
    DateTime? CreatedAt);

public sealed record MeterApiResponse(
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

public sealed record AlertApiResponse(
    int AlertId,
    int ZoneId,
    int? MeterId,
    string Title,
    string? Description,
    string Severity,
    string Status,
    DateTime? CreatedAt);

public sealed record AuditLogApiResponse(
    long LogId,
    int? UserId,
    string Action,
    string? Resource,
    string? Status,
    DateTime? Timestamp);

public sealed record EnterpriseSettingApiResponse(
    int SettingId,
    int? DataRetentionPeriod,
    int? AutoLogoutTimer,
    int? AuditLogRetention,
    string? TimeZone,
    string? DefaultLanguage,
    string? Currency,
    bool? EmailNotifications,
    bool? SmsNotifications,
    string TariffMode = "Slab",
    decimal FixedTariffRate = 5m,
    string DateFormat = "dd/MM/yyyy",
    DateTime? LastRetentionRunAtUtc = null,
    string? LastRetentionSummary = null);

public sealed record UpdateEnterpriseSettingApiRequest(
    int? DataRetentionPeriod,
    int? AutoLogoutTimer,
    int? AuditLogRetention,
    string? TimeZone,
    string? DefaultLanguage,
    string? Currency,
    bool? EmailNotifications,
    bool? SmsNotifications,
    string? TariffMode = null,
    decimal? FixedTariffRate = null,
    string? DateFormat = null);

public sealed record EnterpriseDashboardApiResponse(
    int TotalZones,
    int ActiveZones,
    int DeactivatedZones,
    int TotalMeters,
    int ActiveMeters,
    int DeactivatedMeters,
    int PendingMeters,
    int TotalCriticalAlerts,
    int OpenCriticalAlerts,
    int AcknowledgedCriticalAlerts,
    int ResolvedCriticalAlerts,
    int PendingCriticalAlerts,
    decimal NetworkAveragePerMeterKwh,
    bool HasConsumptionData,
    DateOnly? AsOfDate,
    string? CurrentPeriodLabel,
    string? ComparisonPeriodLabel,
    string Unit,
    string Currency,
    IReadOnlyList<ZoneConsumptionAverageApiResponse> ZoneConsumptionAverages,
    IReadOnlyList<EnterpriseRecentAlertApiResponse> RecentCriticalAlerts);

public sealed record ZoneConsumptionAverageApiResponse(
    int ZoneId,
    string ZoneName,
    string Status,
    int MeterCount,
    int ActiveMeterCount,
    decimal TotalConsumptionKwh,
    decimal AverageConsumptionPerMeterKwh,
    decimal? PreviousAverageConsumptionPerMeterKwh,
    decimal? ChangePercent,
    bool HasData);

public sealed record EnterpriseRecentAlertApiResponse(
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

public sealed record ZoneDashboardApiResponse(
    int ZoneId,
    string ZoneName,
    string? Location,
    string Status,
    int TotalMeters,
    int ActiveMeters,
    int DeactivatedMeters,
    int PendingMeters,
    int PendingAlerts,
    int OpenAlerts,
    int AcknowledgedAlerts,
    int ResolvedAlerts,
    int CriticalPendingAlerts,
    decimal CurrentTotalKwh,
    decimal CurrentAvgPerMeterKwh,
    decimal? PreviousAvgPerMeterKwh,
    decimal? UsageDeltaPercent,
    bool HasConsumptionData,
    bool IsCurrentMonthPartial,
    DateTime? LatestReadingAt,
    DateOnly? LatestReadingDate,
    string? CurrentPeriodLabel,
    string? ComparisonPeriodLabel,
    string Unit,
    string Currency,
    IReadOnlyList<ZoneDashboardChartPointApiResponse> WeeklyConsumptionSeries,
    IReadOnlyList<ZoneDashboardChartPointApiResponse> MonthlyConsumptionSeries);

public sealed record ZoneDashboardChartPointApiResponse(
    string Label,
    DateOnly Date,
    decimal CurrentKwh,
    decimal PreviousKwh,
    bool HasData);

public sealed record EndUserDashboardApiResponse(
    int UserId,
    string CustomerName,
    int? ZoneId,
    string? ZoneName,
    int MeterCount,
    int ActiveMeterCount,
    int? SourceMeterId,
    string? SourceMeterNumber,
    DateTime? LastSyncedAt,
    string? LastReadingSource,
    DateOnly? LatestReadingDate,
    decimal CurrentConsumptionKwh,
    decimal LatestDayConsumptionKwh,
    bool HasConsumptionData,
    int? CurrentBillId,
    DateOnly? CurrentBillingMonth,
    decimal? CurrentBillAmount,
    DateOnly? CurrentBillDueDate,
    string? CurrentBillStatus,
    decimal OutstandingBalance,
    int UnpaidBillCount,
    decimal? LastPaymentAmount,
    DateOnly? LastPaidOn,
    string Unit,
    string Currency,
    IReadOnlyList<EndUserDashboardMeterApiResponse> Meters);

public sealed record EndUserDashboardMeterApiResponse(
    int MeterId,
    string MeterNumber,
    string Status,
    string? TariffCategory,
    decimal? LastReading,
    DateTime? LastSyncedAt,
    string? LastReadingSource);

public sealed record ChartSeriesApiResponse(
    string Scope,
    int? ScopeId,
    int? MeterId,
    string TimeRange,
    string Granularity,
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string Unit,
    decimal TotalCurrentKwh,
    decimal TotalPreviousKwh,
    decimal AveragePerBucketKwh,
    decimal? ChangePercent,
    string? PeakLabel,
    decimal? PeakKwh,
    bool HasData,
    IReadOnlyList<ChartPointApiResponse> Points);

public sealed record ChartPointApiResponse(
    string Label,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal CurrentKwh,
    decimal PreviousKwh,
    bool HasData);

public sealed record UserStatusAnalyticsApiResponse(
    int Year,
    string? RoleFilter,
    int TotalUsers,
    int ActiveUsers,
    int DeactivatedUsers,
    int PendingUsers,
    bool HasData,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<UserStatusCountApiResponse> Breakdown);

public sealed record UserStatusCountApiResponse(
    string Status,
    int Count,
    decimal Percentage);

public sealed record MeterLifecycleAnalyticsApiResponse(
    int Year,
    int? ZoneId,
    int TotalMeters,
    int ActiveMeters,
    int DeactivatedMeters,
    int PendingMeters,
    bool HasData,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<MeterStatusCountApiResponse> Breakdown,
    string SemanticsNote);

public sealed record MeterStatusCountApiResponse(
    string Status,
    int Count,
    decimal Percentage);

public sealed record ZoneUsageReportApiResponse(
    int ZoneId,
    string ZoneName,
    DateOnly From,
    DateOnly To,
    int? MeterId,
    int? UserId,
    string Unit,
    decimal TotalConsumptionKwh,
    decimal AverageDailyConsumptionKwh,
    int MeterCount,
    int ActiveMeterCount,
    int ReadingCount,
    bool HasData,
    IReadOnlyList<ChartPointApiResponse> TrendSeries,
    PagedApiResponse<ZoneUsageReportRowApiResponse> MeterSummaries);

public sealed record ZoneUsageReportRowApiResponse(
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    string Status,
    string? TariffCategory,
    decimal TotalConsumptionKwh,
    decimal AverageDailyKwh,
    int ReadingCount,
    DateTime? LastReadingAt,
    decimal? LastReadingValue);

public sealed record ZoneComparisonReportApiResponse(
    string TimeRange,
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string Unit,
    decimal TotalCurrentKwh,
    decimal TotalPreviousKwh,
    decimal NetworkAveragePerMeterKwh,
    bool HasData,
    IReadOnlyList<ZoneComparisonItemApiResponse> Zones);

public sealed record EnterpriseHeatmapApiResponse(
    string Period,
    int Year,
    int? Month,
    string PeriodLabel,
    DateOnly AsOfDate,
    string Unit,
    decimal MinConsumptionKwh,
    decimal MaxConsumptionKwh,
    bool HasData,
    IReadOnlyList<EnterpriseHeatmapColumnApiResponse> Columns,
    IReadOnlyList<EnterpriseHeatmapRowApiResponse> Rows);

public sealed record EnterpriseHeatmapColumnApiResponse(
    string Key,
    string Label,
    string FullLabel,
    bool IsFuture);

public sealed record EnterpriseHeatmapRowApiResponse(
    int ZoneId,
    string ZoneName,
    string Status,
    decimal TotalConsumptionKwh,
    IReadOnlyList<EnterpriseHeatmapCellApiResponse> Cells);

public sealed record EnterpriseHeatmapCellApiResponse(
    string ColumnKey,
    decimal? ConsumptionKwh,
    string State);

public sealed record ZoneComparisonItemApiResponse(
    int ZoneId,
    string ZoneName,
    string Status,
    int MeterCount,
    int ActiveMeterCount,
    decimal CurrentTotalKwh,
    decimal PreviousTotalKwh,
    decimal CurrentAvgPerMeterKwh,
    decimal? PreviousAvgPerMeterKwh,
    decimal? ChangePercent,
    bool HasData);

public sealed record PagedApiResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasPrevious,
    bool HasNext);

public sealed record ZoneListItemApiResponse(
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

public sealed record ZoneDetailApiResponse(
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

public sealed record UserListItemApiResponse(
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

public sealed record UserDetailApiResponse(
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
    IReadOnlyList<MeterListItemApiResponse> Meters);

public sealed record MeterListItemApiResponse(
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

public sealed record MeterDetailApiResponse(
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
    string? LastReadingSource);

public sealed record BillDayApiResponse(
    int BillDayId,
    int BillId,
    DateOnly ReadingDate,
    decimal MeterReading,
    decimal Consumption,
    decimal Cost);

public sealed record BillListItemApiResponse(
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

public sealed record BillDetailApiResponse(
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
    IReadOnlyList<BillDayApiResponse> BillDays,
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

public sealed record GenerateBillsApiRequest(string BillingMonth, IReadOnlyList<int>? MeterIds = null, bool DryRun = false);
public sealed record GenerateBillsSkippedItemApiResponse(int MeterId, string MeterNumber, string Reason);
public sealed record GenerateBillsApiResponse(string BillingMonth, string TariffMode, bool DryRun, int GeneratedCount, int SkippedCount, IReadOnlyList<GenerateBillsSkippedItemApiResponse> SkippedItems);

public sealed record UpdateRolePermissionItemApiRequest(string RoleName, string PermissionKey, bool IsGranted);
public sealed record UpdateRolePermissionsApiRequest(IReadOnlyList<UpdateRolePermissionItemApiRequest> Permissions);
public sealed record RolePermissionDefinitionApiResponse(string PermissionKey, string DisplayName, string Description, string Category, IReadOnlyList<string> SupportedRoles);
public sealed record RolePermissionMatrixItemApiResponse(int? PermissionId, string RoleName, string PermissionKey, string DisplayName, string Description, string Category, bool IsGranted, bool DefaultGranted, bool IsEditable, string? ProtectionReason, int? UpdatedByUserId, DateTime? UpdatedAtUtc);
public sealed record RolePermissionMatrixApiResponse(IReadOnlyList<string> Roles, IReadOnlyList<RolePermissionDefinitionApiResponse> Catalog, IReadOnlyList<RolePermissionMatrixItemApiResponse> Permissions);

public sealed record MeterReadingListItemApiResponse(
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

public sealed record AlertListItemApiResponse(
    int AlertId,
    int ZoneId,
    string ZoneName,
    int? MeterId,
    string? MeterNumber,
    string Title,
    string? Description,
    string Severity,
    string Status,
      DateTime? CreatedAt,
      string? RuleType = null,
      int? OwnerUserId = null,
      string? OwnerName = null);

public sealed record NotificationListItemApiResponse(
    int NotificationId,
    int UserId,
    string UserName,
    string Title,
    string? Message,
    string? Type,
    bool IsRead,
    DateTime? CreatedAt);

public sealed record NotificationDeliveryApiResponse(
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

public sealed record AuditLogListItemApiResponse(
    long LogId,
    int? UserId,
    string? UserName,
    string? UserEmail,
    string? UserRole,
    string Action,
    string? Resource,
    string? Status,
    DateTime? Timestamp);

public sealed record ZoneSettingDetailApiResponse(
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

public sealed record UserNotificationPreferenceApiResponse(
    int PreferenceId,
    int UserId,
    string FullName,
    string Email,
    bool EmailNotifications,
    bool SmsNotifications,
    DateTime? UpdatedAt);

public sealed record UnreadCountApiResponse(int UnreadCount);

public sealed record NotificationApiResponse(
    int NotificationId,
    int UserId,
    string Title,
    string? Message,
    string? Type,
    bool IsRead,
    DateTime? CreatedAt);

public sealed record NotificationActionApiResponse(
    NotificationApiResponse Notification,
    int UnreadCount);

public sealed record MarkAllNotificationsReadApiResponse(
    int MarkedCount,
    int UnreadCount);

public sealed record ApiFileDownload(
    byte[] Content,
    string ContentType,
    string FileName);

public sealed record CreateUserApiRequest(
    string FullName,
    string Email,
    string? Phone = null,
    string Role = "Consumer",
    int? ZoneId = null,
    string? ClientApp = null);

public sealed record UpdateUserStatusApiRequest(
    string Status,
    string? Reason = null);

public sealed record ResendSetupApiRequest(
    string? ClientApp = null);

public sealed record CreateMeterApiRequest(
    string MeterNumber,
    int OwnerUserId,
    int? ZoneId = null,
    string? Address = null,
    DateOnly? InstalledDate = null,
    string? TariffCategory = null,
    string Status = "Active",
    decimal? LastReading = null,
    decimal? Latitude = null,
    decimal? Longitude = null);

public sealed record UpdateMeterStatusApiRequest(
    string Status,
    string? Reason = null);

public sealed record CsvRowErrorApiResponse(
    int RowNumber,
    string Field,
    string Message);

public sealed record CustomerImportRowApiInput(
    int RowNumber,
    string FullName,
    string Email,
    string? Phone = null);

public sealed record CustomerImportPreviewRowApiResponse(
    int RowNumber,
    string FullName,
    string Email,
    string? Phone,
    bool IsValid,
    IReadOnlyList<string> Errors);

public sealed record CustomerImportPreviewApiResponse(
    int TotalRows,
    int ValidCount,
    int ErrorCount,
    bool CanConfirm,
    int ZoneId,
    IReadOnlyList<CustomerImportPreviewRowApiResponse> Rows,
    IReadOnlyList<CsvRowErrorApiResponse> Errors);

public sealed record ConfirmCustomerImportApiRequest(
    IReadOnlyList<CustomerImportRowApiInput> Rows,
    string? ClientApp = null);

public sealed record ImportedCustomerOutcomeApiResponse(
    int RowNumber,
    UserApiResponse User,
    string EmailDeliveryStatus,
    string? EmailDeliveryMessage);

public sealed record ConfirmCustomerImportApiResponse(
    int ImportedCount,
    IReadOnlyList<ImportedCustomerOutcomeApiResponse> Customers,
    int EmailFailureCount);

public sealed record MeterImportRowApiInput(
    int RowNumber,
    string MeterNumber,
    string OwnerEmail,
    string? Address = null,
    DateOnly? InstalledDate = null,
    string? TariffCategory = null,
    string Status = "Active",
    decimal? LastReading = null,
    decimal? Latitude = null,
    decimal? Longitude = null);

public sealed record MeterImportPreviewRowApiResponse(
    int RowNumber,
    string MeterNumber,
    string OwnerEmail,
    int? OwnerUserId,
    string? Address,
    DateOnly? InstalledDate,
    string? TariffCategory,
    string Status,
    decimal? LastReading,
    bool IsValid,
    IReadOnlyList<string> Errors);

public sealed record MeterImportPreviewApiResponse(
    int TotalRows,
    int ValidCount,
    int ErrorCount,
    bool CanConfirm,
    int ZoneId,
    IReadOnlyList<MeterImportPreviewRowApiResponse> Rows,
    IReadOnlyList<CsvRowErrorApiResponse> Errors);

public sealed record ConfirmMeterImportApiRequest(
    IReadOnlyList<MeterImportRowApiInput> Rows);

public sealed record ConfirmMeterImportApiResponse(
    int ImportedCount,
    IReadOnlyList<MeterApiResponse> Meters);

public sealed record BulkDeactivateMetersApiRequest(
    IReadOnlyList<int> MeterIds,
    string? Reason = null);

public sealed record BulkMeterOutcomeApiResponse(
    int MeterId,
    string? MeterNumber,
    string Outcome,
    string? ErrorCode = null,
    string? Message = null);

public sealed record BulkMeterDeactivationApiResponse(
    int RequestedCount,
    int SucceededCount,
    int SkippedCount,
    int FailedCount,
    IReadOnlyList<BulkMeterOutcomeApiResponse> Outcomes);

public sealed record SubmitBulkMeterCommandApiRequest(string CommandType, IReadOnlyList<int> MeterIds, string? IdempotencyKey = null);
public sealed record BulkMeterCommandSubmissionApiResponse(long RequestId, Guid CorrelationId, string CommandType, int TotalCount, string Status, DateTime CreatedAtUtc);
public sealed record BulkMeterCommandRequestApiResponse(long RequestId, Guid CorrelationId, int RequestedByUserId, string RequestedByName, string RequestedByRole, int? ScopeZoneId, string CommandType, int TotalCount, string Status, DateTime CreatedAtUtc, DateTime? CompletedAtUtc);
public sealed record BulkMeterCommandSummaryApiResponse(long RequestId, Guid CorrelationId, string CommandType, string Status, int TotalCount, int PendingCount, int QueuedCount, int ProcessingCount, int SucceededCount, int FailedCount, DateTime CreatedAtUtc, DateTime? CompletedAtUtc);
public sealed record MeterCommandApiResponse(long CommandId, long RequestId, int MeterId, string MeterNumber, int ZoneId, string CommandType, string Status, int AttemptCount, string? ResultSummary, string? ResultPayloadJson, string? ErrorMessage, DateTime? QueuedAtUtc, DateTime? ClaimedAtUtc, DateTime? CompletedAtUtc);

public sealed record ZoneSettingApiResponse(
    int SettingId,
    int ZoneId,
    decimal? HighConsumptionThreshold,
    decimal? LowConsumptionThreshold,
    int? AbnormalReadingFrequency,
    int? InactiveMeterDuration,
    bool? EmailNotifications,
    bool? SmsNotifications,
    DateTime? UpdatedAt = null);

public sealed record UpdateZoneSettingApiRequest(
    decimal? HighConsumptionThreshold = null,
    decimal? LowConsumptionThreshold = null,
    int? AbnormalReadingFrequency = null,
    int? InactiveMeterDuration = null,
    bool? EmailNotifications = null,
    bool? SmsNotifications = null);

public sealed record UpdateAlertStatusApiRequest(
    string Status,
    string? Notes = null);

public sealed record CreatePaymentOrderApiRequest(
    string Provider = "Razorpay",
    string? PaymentMethod = null,
    string? IdempotencyKey = null);

public sealed record PaymentOrderApiResponse(
    long PaymentTransactionId,
    int BillId,
    string Provider,
    string? GatewayOrderId,
    decimal Amount,
    long AmountMinorUnits,
    string Currency,
    DateTime? ExpiresAtUtc,
    string? RazorpayKeyId);

public sealed record ExecuteMockPaymentApiRequest(
    long PaymentTransactionId,
    string PaymentMethod,
    string SimulateOutcome);

public sealed record VerifyRazorpayPaymentApiRequest(
    long PaymentTransactionId,
    string RazorpayOrderId,
    string RazorpayPaymentId,
    string RazorpaySignature);

public sealed record PaymentResultApiResponse(
    long PaymentTransactionId,
    int BillId,
    string Provider,
    string? PaymentMethod,
    decimal Amount,
    string Currency,
    string Status,
    string? GatewayOrderId,
    string? GatewayPaymentId,
    string? ReceiptNumber,
    string? FailureCode,
    string? FailureReason,
    DateTime CreatedAtUtc,
    DateTime? VerifiedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record PaymentTransactionApiResponse(
    long PaymentTransactionId,
    int BillId,
    int MeterId,
    string MeterNumber,
    string BillingMonth,
    int UserId,
    string CustomerName,
    string Provider,
    string? PaymentMethod,
    decimal Amount,
    string Currency,
    string Status,
    string? GatewayOrderId,
    string? GatewayPaymentId,
    string? ReceiptNumber,
    string? FailureReason,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record PaymentReceiptMetadataApiResponse(
    long PaymentTransactionId,
    string ReceiptNumber,
    int BillId,
    string MeterNumber,
    string CustomerName,
    string BillingMonth,
    decimal Amount,
    string Currency,
    string Provider,
    string? PaymentMethod,
    string? GatewayPaymentId,
    DateTime CompletedAtUtc);
