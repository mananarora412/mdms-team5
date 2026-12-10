namespace MDMS.Web.Services.ApiClient;

public interface IMdmsApiClient
{
    Task<ApiReadResult<UserProfileApiResponse>> GetMyProfileAsync(CancellationToken cancellationToken = default);
    Task<ApiReadResult<UserProfileApiResponse>> UpdateMyProfileAsync(UpdateProfileApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<ChangePasswordApiResponse>> ChangeMyPasswordAsync(ChangePasswordApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<UserNotificationPreferenceApiResponse>> GetMyNotificationPreferencesAsync(CancellationToken cancellationToken = default);
    Task<ApiReadResult<UserNotificationPreferenceApiResponse>> UpdateMyNotificationPreferencesAsync(UpdateNotificationPreferenceApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<SessionActivityApiResponse>> RecordSessionActivityAsync(CancellationToken cancellationToken = default);
    Task<ApiReadResult<ClientConfigurationApiResponse>> GetClientConfigurationAsync(CancellationToken cancellationToken = default);
    Task<ApiReadResult<UserUiPreferencesApiResponse>> GetMyUiPreferencesAsync(CancellationToken cancellationToken = default);
    Task<ApiReadResult<UserUiPreferencesApiResponse>> UpdateMyUiPreferencesAsync(UpdateUserUiPreferencesApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<ZoneMutationApiResponse>> CreateZoneAsync(CreateZoneApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<EnterpriseMapSummaryApiResponse>> GetEnterpriseMapSummaryAsync(CancellationToken cancellationToken = default);
    Task<ApiReadResult<ZoneMutationApiResponse>> UpdateZoneAsync(int zoneId, UpdateZoneApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<ZoneDeactivationImpactApiResponse>> GetZoneDeactivationImpactAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<ApiReadResult<ZoneMutationApiResponse>> UpdateZoneStatusAsync(int zoneId, UpdateStatusApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<UserMutationApiResponse>> UpdateUserStatusAsync(int userId, UpdateStatusApiRequest request, CancellationToken cancellationToken = default);
    Task<ApiReadResult<MeterMutationApiResponse>> UpdateMeterStatusAsync(int meterId, UpdateStatusApiRequest request, CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<ZoneApiResponse>>> GetZonesAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ZoneApiResponse>> GetZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<UserApiResponse>>> GetUsersAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserApiResponse>> GetUserAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<UserApiResponse>>> GetUsersByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<MeterApiResponse>>> GetMetersAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MeterApiResponse>> GetMeterAsync(
        int meterId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<MeterApiResponse>>> GetMetersByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<EnterpriseDashboardApiResponse>> GetEnterpriseDashboardAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ZoneDashboardApiResponse>> GetZoneDashboardAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<EndUserDashboardApiResponse>> GetEndUserDashboardAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ChartSeriesApiResponse>> GetConsumptionAnalyticsAsync(
        string scope,
        int? scopeId = null,
        int? meterId = null,
        string? timeRange = null,
        string? granularity = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserStatusAnalyticsApiResponse>> GetUserStatusAnalyticsAsync(
        int? year = null,
        string? role = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MeterLifecycleAnalyticsApiResponse>> GetMeterLifecycleAnalyticsAsync(
        int? year = null,
        int? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ZoneComparisonReportApiResponse>> GetZoneComparisonReportAsync(
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<EnterpriseHeatmapApiResponse>> GetEnterpriseConsumptionHeatmapAsync(
        string period = "Month",
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> ExportZoneComparisonReportAsync(
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string format = "csv",
        int? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> ExportAuditLogsAsync(
        AuditLogPagedApiQuery? query = null,
        string format = "csv",
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ZoneUsageReportApiResponse>> GetZoneUsageReportAsync(
        int zoneId,
        DateOnly? from = null,
        DateOnly? to = null,
        int? meterId = null,
        int page = 1,
        int pageSize = 10,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> ExportZoneUsageReportAsync(
        int zoneId,
        DateOnly? from = null,
        DateOnly? to = null,
        int? meterId = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        string format = "csv",
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> ExportMeterUsageReportAsync(
        int meterId,
        DateOnly? from = null,
        DateOnly? to = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        string format = "csv",
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<AlertApiResponse>>> GetAlertsAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<AlertApiResponse>> GetAlertAsync(
        int alertId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<AlertApiResponse>>> GetAlertsByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<AuditLogApiResponse>>> GetAuditLogsAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<AuditLogApiResponse>> GetAuditLogAsync(
        long logId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<AuditLogApiResponse>>> GetAuditLogsByUserAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<EnterpriseSettingApiResponse>>> GetEnterpriseSettingsAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<EnterpriseSettingApiResponse>> GetCurrentEnterpriseSettingAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<EnterpriseSettingApiResponse>> UpdateEnterpriseSettingAsync(
        UpdateEnterpriseSettingApiRequest request,
        CancellationToken cancellationToken = default);
    Task<ApiReadResult<RolePermissionMatrixApiResponse>> GetRolePermissionMatrixAsync(CancellationToken cancellationToken = default);
    Task<ApiReadResult<RolePermissionMatrixApiResponse>> UpdateRolePermissionMatrixAsync(UpdateRolePermissionsApiRequest request, CancellationToken cancellationToken = default);

    Task<ApiReadResult<EnterpriseSettingApiResponse>> GetEnterpriseSettingAsync(
        int settingId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<ZoneListItemApiResponse>>> GetZonesPagedAsync(
        ZonePagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ZoneDetailApiResponse>> GetZoneDetailsAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<UserListItemApiResponse>>> GetUsersPagedAsync(
        UserPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserDetailApiResponse>> GetUserDetailsAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<MeterListItemApiResponse>>> GetMetersPagedAsync(
        MeterPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MeterDetailApiResponse>> GetMeterDetailsAsync(
        int meterId,
        int? zoneId = null,
        int? userId = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<BillListItemApiResponse>>> GetBillsPagedAsync(
        BillPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);
    Task<ApiReadResult<GenerateBillsApiResponse>> GenerateBillsAsync(GenerateBillsApiRequest request, CancellationToken cancellationToken = default);

    Task<ApiReadResult<BillDetailApiResponse>> GetBillDetailsAsync(
        int billId,
        int? userId = null,
        int? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<MeterReadingListItemApiResponse>>> GetMeterReadingsPagedAsync(
        MeterReadingPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<BulkMeterCommandSubmissionApiResponse>> SubmitBulkMeterCommandAsync(
        SubmitBulkMeterCommandApiRequest request,
        CancellationToken cancellationToken = default);
    Task<ApiReadResult<PagedApiResponse<BulkMeterCommandRequestApiResponse>>> GetBulkMeterCommandsPagedAsync(
        BulkMeterCommandPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);
    Task<ApiReadResult<BulkMeterCommandSummaryApiResponse>> GetBulkMeterCommandSummaryAsync(
        long requestId,
        CancellationToken cancellationToken = default);
    Task<ApiReadResult<PagedApiResponse<MeterCommandApiResponse>>> GetMeterCommandsPagedAsync(
        long requestId,
        MeterCommandPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<AlertListItemApiResponse>>> GetAlertsPagedAsync(
        AlertPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<NotificationListItemApiResponse>>> GetNotificationsPagedAsync(
        NotificationPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<NotificationDeliveryApiResponse>>> GetNotificationDeliveriesPagedAsync(
        NotificationDeliveryPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<AuditLogListItemApiResponse>>> GetAuditLogsPagedAsync(
        AuditLogPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<ZoneSettingDetailApiResponse>>> GetZoneSettingsDetailsAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ZoneSettingDetailApiResponse>> GetZoneSettingDetailsByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserNotificationPreferenceApiResponse>> GetUserNotificationPreferencesAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> DownloadBillPdfAsync(
        int billId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<NotificationApiResponse>>> GetLatestNotificationsAsync(
        int limit = 10,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UnreadCountApiResponse>> GetUnreadNotificationCountAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<NotificationActionApiResponse>> MarkNotificationReadAsync(
        int notificationId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MarkAllNotificationsReadApiResponse>> MarkAllNotificationsReadAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ZoneSettingApiResponse>> UpdateZoneSettingAsync(
        int zoneId,
        UpdateZoneSettingApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<AlertApiResponse>> AcknowledgeAlertAsync(
        int alertId,
        UpdateAlertStatusApiRequest? request = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<AlertApiResponse>> ResolveAlertAsync(
        int alertId,
        UpdateAlertStatusApiRequest? request = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserMutationApiResponse>> CreateUserAsync(
        CreateUserApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserMutationApiResponse>> UpdateUserAsync(
        int userId,
        UpdateUserApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserMutationApiResponse>> UpdateUserStatusAsync(
        int userId,
        UpdateUserStatusApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserMutationApiResponse>> ResendUserSetupAsync(
        int userId,
        ResendSetupApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MeterApiResponse>> CreateMeterAsync(
        CreateMeterApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MeterApiResponse>> UpdateMeterAsync(
        int meterId,
        UpdateMeterApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MeterApiResponse>> UpdateMeterStatusAsync(
        int meterId,
        UpdateMeterStatusApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> DownloadCustomerTemplateAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<CustomerImportPreviewApiResponse>> PreviewCustomersCsvAsync(
        Stream fileStream,
        string fileName,
        string? contentType,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ConfirmCustomerImportApiResponse>> ConfirmCustomersImportAsync(
        ConfirmCustomerImportApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> DownloadMeterTemplateAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<MeterImportPreviewApiResponse>> PreviewMetersCsvAsync(
        Stream fileStream,
        string fileName,
        string? contentType,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ConfirmMeterImportApiResponse>> ConfirmMetersImportAsync(
        ConfirmMeterImportApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> ExportMetersCsvAsync(
        MeterPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<BulkMeterDeactivationApiResponse>> BulkDeactivateMetersAsync(
        BulkDeactivateMetersApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PaymentOrderApiResponse>> CreatePaymentOrderAsync(
        int billId,
        CreatePaymentOrderApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PaymentResultApiResponse>> ExecuteMockPaymentAsync(
        int billId,
        ExecuteMockPaymentApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PaymentResultApiResponse>> VerifyRazorpayPaymentAsync(
        VerifyRazorpayPaymentApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PagedApiResponse<PaymentTransactionApiResponse>>> GetPaymentsPagedAsync(
        PaymentPagedApiQuery? query = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PaymentReceiptMetadataApiResponse>> GetPaymentReceiptMetadataAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ApiFileDownload>> DownloadPaymentReceiptPdfAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default);
}
