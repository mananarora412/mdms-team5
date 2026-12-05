using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IDashboardReadService
{
    Task<EnterpriseDashboardDto> GetEnterpriseDashboardAsync(CancellationToken cancellationToken = default);
    Task<EnterpriseMapSummaryDto> GetEnterpriseMapSummaryAsync(CancellationToken cancellationToken = default);
    Task<ZoneDashboardDto?> GetZoneDashboardAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<EndUserDashboardDto?> GetEndUserDashboardAsync(int userId, CancellationToken cancellationToken = default);
}
