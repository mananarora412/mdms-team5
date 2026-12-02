using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace MDMS.Web.Services.ApiClient;

public sealed class MdmsApiClient(HttpClient httpClient) : IMdmsApiClient
{
    public Task<ApiReadResult<IReadOnlyList<ZoneApiResponse>>> GetZonesAsync(
        CancellationToken cancellationToken = default)
        => GetListAsync<ZoneApiResponse>("api/zones", "The backend returned no zone data.", cancellationToken);

    public Task<ApiReadResult<ZoneApiResponse>> GetZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
        => GetAsync<ZoneApiResponse>($"api/zones/{zoneId}", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<UserApiResponse>>> GetUsersAsync(
        CancellationToken cancellationToken = default)
        => GetListAsync<UserApiResponse>("api/users", "The backend returned no user data.", cancellationToken);

    public Task<ApiReadResult<UserApiResponse>> GetUserAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetAsync<UserApiResponse>($"api/users/{userId}", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<UserApiResponse>>> GetUsersByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
        => GetListAsync<UserApiResponse>($"api/users/zone/{zoneId}", "The backend returned no zone user data.", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<MeterApiResponse>>> GetMetersAsync(
        CancellationToken cancellationToken = default)
        => GetListAsync<MeterApiResponse>("api/meters", "The backend returned no meter data.", cancellationToken);

    public Task<ApiReadResult<MeterApiResponse>> GetMeterAsync(
        int meterId,
        CancellationToken cancellationToken = default)
        => GetAsync<MeterApiResponse>($"api/meters/{meterId}", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<MeterApiResponse>>> GetMetersByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
        => GetListAsync<MeterApiResponse>($"api/meters/zone/{zoneId}", "The backend returned no zone meter data.", cancellationToken);

    public Task<ApiReadResult<EnterpriseDashboardApiResponse>> GetEnterpriseDashboardAsync(
        CancellationToken cancellationToken = default)
        => GetAsync<EnterpriseDashboardApiResponse>("api/dashboards/enterprise", cancellationToken);

    public Task<ApiReadResult<ChartSeriesApiResponse>> GetConsumptionAnalyticsAsync(
        string scope,
        int? scopeId = null,
        int? meterId = null,
        string? timeRange = null,
        string? granularity = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var query = new Dictionary<string, string?>
        {
            ["scope"] = scope,
        };

        if (scopeId.HasValue) query["scopeId"] = scopeId.Value.ToString(CultureInfo.InvariantCulture);
        if (meterId.HasValue) query["meterId"] = meterId.Value.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(timeRange)) query["timeRange"] = timeRange.Trim();
        if (!string.IsNullOrWhiteSpace(granularity)) query["granularity"] = granularity.Trim();
        if (from.HasValue) query["from"] = from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (to.HasValue) query["to"] = to.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var uri = QueryHelpers.AddQueryString("api/analytics/consumption", query);
        return GetAsync<ChartSeriesApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<UserStatusAnalyticsApiResponse>> GetUserStatusAnalyticsAsync(
        int? year = null,
        string? role = null,
        CancellationToken cancellationToken = default)
    {
        var query = new Dictionary<string, string?>();
        if (year.HasValue) query["year"] = year.Value.ToString(CultureInfo.InvariantCulture);
        if (!string.IsNullOrWhiteSpace(role)) query["role"] = role.Trim();

        var uri = query.Count > 0
            ? QueryHelpers.AddQueryString("api/analytics/user-status", query)
            : "api/analytics/user-status";

        return GetAsync<UserStatusAnalyticsApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<ZoneComparisonReportApiResponse>> GetZoneComparisonReportAsync(
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var query = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(timeRange)) query["timeRange"] = timeRange.Trim();
        if (from.HasValue) query["from"] = from.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (to.HasValue) query["to"] = to.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        var uri = query.Count > 0
            ? QueryHelpers.AddQueryString("api/reports/zone-comparison", query)
            : "api/reports/zone-comparison";

        return GetAsync<ZoneComparisonReportApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<IReadOnlyList<AlertApiResponse>>> GetAlertsAsync(
        CancellationToken cancellationToken = default)
        => GetListAsync<AlertApiResponse>("api/alerts", "The backend returned no alert data.", cancellationToken);

    public Task<ApiReadResult<AlertApiResponse>> GetAlertAsync(
        int alertId,
        CancellationToken cancellationToken = default)
        => GetAsync<AlertApiResponse>($"api/alerts/{alertId}", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<AlertApiResponse>>> GetAlertsByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
        => GetListAsync<AlertApiResponse>($"api/alerts/zone/{zoneId}", "The backend returned no zone alert data.", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<AuditLogApiResponse>>> GetAuditLogsAsync(
        CancellationToken cancellationToken = default)
        => GetListAsync<AuditLogApiResponse>("api/auditlogs", "The backend returned no audit log data.", cancellationToken);

    public Task<ApiReadResult<AuditLogApiResponse>> GetAuditLogAsync(
        long logId,
        CancellationToken cancellationToken = default)
        => GetAsync<AuditLogApiResponse>($"api/auditlogs/{logId}", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<AuditLogApiResponse>>> GetAuditLogsByUserAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetListAsync<AuditLogApiResponse>($"api/auditlogs/user/{userId}", "The backend returned no user audit log data.", cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<EnterpriseSettingApiResponse>>> GetEnterpriseSettingsAsync(
        CancellationToken cancellationToken = default)
        => GetListAsync<EnterpriseSettingApiResponse>("api/enterprisesettings", "The backend returned no enterprise settings.", cancellationToken);

    public Task<ApiReadResult<EnterpriseSettingApiResponse>> GetEnterpriseSettingAsync(
        int settingId,
        CancellationToken cancellationToken = default)
        => GetAsync<EnterpriseSettingApiResponse>($"api/enterprisesettings/{settingId}", cancellationToken);

    private async Task<ApiReadResult<IReadOnlyList<T>>> GetListAsync<T>(
        string relativeUri,
        string emptyErrorMessage,
        CancellationToken cancellationToken)
    {
        var result = await GetAsync<List<T>>(relativeUri, cancellationToken);
        return result.IsSuccess && result.Value is not null
            ? ApiReadResult<IReadOnlyList<T>>.Success(result.Value)
            : ApiReadResult<IReadOnlyList<T>>.Failure(result.ErrorMessage ?? emptyErrorMessage);
    }

    private async Task<ApiReadResult<T>> GetAsync<T>(
        string relativeUri,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.GetAsync(relativeUri, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var statusCode = (int)response.StatusCode;
                return ApiReadResult<T>.Failure(
                    statusCode == 404
                        ? "The requested demo record was not found."
                        : $"The backend request failed with HTTP {statusCode}.");
            }

            var value = await response.Content.ReadFromJsonAsync<T>(
                cancellationToken: cancellationToken);

            return value is null
                ? ApiReadResult<T>.Failure("The backend returned an empty response.")
                : ApiReadResult<T>.Success(value);
        }
        catch (HttpRequestException)
        {
            return ApiReadResult<T>.Failure(
                "The backend API could not be reached. Check that it is running and try again.");
        }
        catch (JsonException)
        {
            return ApiReadResult<T>.Failure(
                "The backend returned data in an unexpected format.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiReadResult<T>.Failure(
                "The backend request timed out. Try again in a moment.");
        }
    }
}
