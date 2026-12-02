namespace MDMS.Web.Services.ApiClient;

public interface IMdmsApiClient
{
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

    Task<ApiReadResult<ZoneComparisonReportApiResponse>> GetZoneComparisonReportAsync(
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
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

    Task<ApiReadResult<EnterpriseSettingApiResponse>> GetEnterpriseSettingAsync(
        int settingId,
        CancellationToken cancellationToken = default);
}
