using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IReportReadService
{
    Task<ZoneUsageReportDto?> GetZoneUsageReportAsync(
        int zoneId,
        DateOnly? from,
        DateOnly? to,
        int? meterId,
        int? userId,
        PagedQuery pagedQuery,
        CancellationToken cancellationToken = default);

    Task<ZoneComparisonReportDto> GetZoneComparisonReportAsync(
        string timeRange,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default);

    Task<MeterUsageReportDto?> GetMeterUsageReportAsync(
        int meterId,
        DateOnly? from,
        DateOnly? to,
        PagedQuery pagedQuery,
        CancellationToken cancellationToken = default);
}
