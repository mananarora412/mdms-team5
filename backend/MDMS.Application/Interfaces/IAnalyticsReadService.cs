using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IAnalyticsReadService
{
    Task<ChartSeriesDto?> GetConsumptionAnalyticsAsync(
        string scope,
        int? scopeId,
        int? meterId,
        string timeRange,
        string? granularity,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    Task<UserStatusAnalyticsDto> GetUserStatusAnalyticsAsync(
        int year,
        string? role,
        CancellationToken cancellationToken = default);

    Task<MeterLifecycleAnalyticsDto?> GetMeterLifecycleAnalyticsAsync(
        int? year,
        int? zoneId,
        CancellationToken cancellationToken = default);

    Task<EnterpriseHeatmapDto> GetEnterpriseConsumptionHeatmapAsync(
        string period,
        CancellationToken cancellationToken = default);
}
