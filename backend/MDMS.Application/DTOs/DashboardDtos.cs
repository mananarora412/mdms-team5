namespace MDMS.Application.DTOs;

public sealed record EnterpriseDashboardDto(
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
    IReadOnlyList<ZoneConsumptionAverageDto> ZoneConsumptionAverages,
    IReadOnlyList<EnterpriseRecentAlertDto> RecentCriticalAlerts,
    DateTime? LastSyncedAtUtc = null);

public sealed record ZoneConsumptionAverageDto(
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

public sealed record EnterpriseRecentAlertDto(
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

public sealed record ZoneDashboardDto(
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
    IReadOnlyList<ZoneDashboardChartPointDto> WeeklyConsumptionSeries,
    IReadOnlyList<ZoneDashboardChartPointDto> MonthlyConsumptionSeries);

public sealed record ZoneDashboardChartPointDto(
    string Label,
    DateOnly Date,
    decimal CurrentKwh,
    decimal PreviousKwh,
    bool HasData);

public sealed record EndUserDashboardDto(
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
    IReadOnlyList<EndUserDashboardMeterDto> Meters);

public sealed record EndUserDashboardMeterDto(
    int MeterId,
    string MeterNumber,
    string Status,
    string? TariffCategory,
    decimal? LastReading,
    DateTime? LastSyncedAt,
    string? LastReadingSource);

public sealed record EnterpriseMapSummaryDto(
    DateOnly? AsOfDate,
    string? CurrentPeriodLabel,
    string Unit,
    IReadOnlyList<EnterpriseZoneMapItemDto> Zones);

public sealed record EnterpriseZoneMapItemDto(
    int ZoneId,
    string ZoneName,
    string? Location,
    string Status,
    decimal? Latitude,
    decimal? Longitude,
    int UserCount,
    int CustomerCount,
    int MeterCount,
    int ActiveMeterCount,
    decimal CurrentMonthConsumptionKwh,
    int CriticalAlertCount,
    bool HasConsumptionData);
