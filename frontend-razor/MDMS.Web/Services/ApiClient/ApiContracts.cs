namespace MDMS.Web.Services.ApiClient;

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
    decimal? LastReading);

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
    bool? SmsNotifications);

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
