namespace MDMS.Web.Services.ApiClient;

public interface IMdmsApiClient
{
    Task<ApiReadResult<IReadOnlyList<ZoneApiResponse>>> GetZonesAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<IReadOnlyList<UserApiResponse>>> GetUsersAsync(
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<UserApiResponse>> GetUserAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<EndUserDashboardApiResponse>> GetEndUserDashboardAsync(
        int userId,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ChartSeriesApiResponse>> GetUserConsumptionAnalyticsAsync(
        int userId,
        string timeRange,
        CancellationToken cancellationToken = default);
}
