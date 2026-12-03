using System.Net.Http.Json;
using System.Text.Json;

namespace MDMS.Web.Services.ApiClient;

public sealed class MdmsApiClient(HttpClient httpClient) : IMdmsApiClient
{
    public async Task<ApiReadResult<IReadOnlyList<ZoneApiResponse>>> GetZonesAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await GetAsync<List<ZoneApiResponse>>("api/zones", cancellationToken);
        return result.IsSuccess && result.Value is not null
            ? ApiReadResult<IReadOnlyList<ZoneApiResponse>>.Success(result.Value)
            : ApiReadResult<IReadOnlyList<ZoneApiResponse>>.Failure(
                result.ErrorMessage ?? "The backend returned no zone data.");
    }

    public async Task<ApiReadResult<IReadOnlyList<UserApiResponse>>> GetUsersAsync(
        CancellationToken cancellationToken = default)
    {
        var result = await GetAsync<List<UserApiResponse>>("api/users", cancellationToken);
        return result.IsSuccess && result.Value is not null
            ? ApiReadResult<IReadOnlyList<UserApiResponse>>.Success(result.Value)
            : ApiReadResult<IReadOnlyList<UserApiResponse>>.Failure(
                result.ErrorMessage ?? "The backend returned no user data.");
    }

    public Task<ApiReadResult<UserApiResponse>> GetUserAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetAsync<UserApiResponse>($"api/users/{userId}", cancellationToken);

    public Task<ApiReadResult<EndUserDashboardApiResponse>> GetEndUserDashboardAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetAsync<EndUserDashboardApiResponse>(
            $"api/dashboards/end-user?userId={userId}",
            cancellationToken);

    public Task<ApiReadResult<ChartSeriesApiResponse>> GetUserConsumptionAnalyticsAsync(
        int userId,
        string timeRange,
        CancellationToken cancellationToken = default)
    {
        var normalizedTimeRange = string.IsNullOrWhiteSpace(timeRange)
            ? "Week"
            : timeRange.Trim();
        var relativeUri = $"api/analytics/consumption?scope=user&scopeId={userId}&timeRange={Uri.EscapeDataString(normalizedTimeRange)}";
        return GetAsync<ChartSeriesApiResponse>(relativeUri, cancellationToken);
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
