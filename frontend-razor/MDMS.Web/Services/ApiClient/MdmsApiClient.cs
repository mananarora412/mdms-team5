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
        => GetUserConsumptionAnalyticsAsync(userId, timeRange, null, null, null, cancellationToken);

    public Task<ApiReadResult<ChartSeriesApiResponse>> GetUserConsumptionAnalyticsAsync(
        int userId,
        string timeRange,
        int? meterId,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var normalizedTimeRange = string.IsNullOrWhiteSpace(timeRange)
            ? "Week"
            : timeRange.Trim();
        var queryParts = new List<string>
        {
            "scope=user",
            $"scopeId={userId}",
            $"timeRange={Uri.EscapeDataString(normalizedTimeRange)}",
        };

        if (meterId is > 0)
        {
            queryParts.Add($"meterId={meterId.Value}");
        }

        if (from.HasValue && to.HasValue)
        {
            queryParts.Add($"from={from.Value:yyyy-MM-dd}");
            queryParts.Add($"to={to.Value:yyyy-MM-dd}");
        }

        var relativeUri = $"api/analytics/consumption?{string.Join("&", queryParts)}";
        return GetAsync<ChartSeriesApiResponse>(relativeUri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<BillListItemApiResponse>>> GetBillsPagedAsync(
        int? userId = null,
        int page = 1,
        int pageSize = 10,
        string? status = null,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        var queryParts = new List<string>
        {
            $"page={Math.Max(1, page)}",
            $"pageSize={Math.Clamp(pageSize, 1, 100)}",
        };

        if (userId is > 0)
        {
            queryParts.Add($"userId={userId.Value}");
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            queryParts.Add($"status={Uri.EscapeDataString(status.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(sortBy))
        {
            queryParts.Add($"sortBy={Uri.EscapeDataString(sortBy.Trim())}");
        }

        if (!string.IsNullOrWhiteSpace(sortDir))
        {
            queryParts.Add($"sortDir={Uri.EscapeDataString(sortDir.Trim())}");
        }

        var relativeUri = $"api/bills/paged?{string.Join("&", queryParts)}";
        return GetAsync<PagedApiResponse<BillListItemApiResponse>>(relativeUri, cancellationToken);
    }

    public Task<ApiReadResult<BillDetailApiResponse>> GetBillDetailsAsync(
        int billId,
        int? userId = null,
        CancellationToken cancellationToken = default)
    {
        var relativeUri = userId is > 0
            ? $"api/bills/{billId}/details?userId={userId.Value}"
            : $"api/bills/{billId}/details";
        return GetAsync<BillDetailApiResponse>(relativeUri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<MeterListItemApiResponse>>> GetMetersPagedAsync(
        int? userId = null,
        int? zoneId = null,
        int page = 1,
        int pageSize = 20,
        string? status = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        var queryParts = new List<string>
        {
            $"page={Math.Max(1, page)}",
            $"pageSize={Math.Clamp(pageSize, 1, 100)}",
        };

        if (userId is > 0) queryParts.Add($"userId={userId.Value}");
        if (zoneId is > 0) queryParts.Add($"zoneId={zoneId.Value}");
        if (!string.IsNullOrWhiteSpace(status)) queryParts.Add($"status={Uri.EscapeDataString(status.Trim())}");
        if (!string.IsNullOrWhiteSpace(search)) queryParts.Add($"search={Uri.EscapeDataString(search.Trim())}");
        if (!string.IsNullOrWhiteSpace(sortBy)) queryParts.Add($"sortBy={Uri.EscapeDataString(sortBy.Trim())}");
        if (!string.IsNullOrWhiteSpace(sortDir)) queryParts.Add($"sortDir={Uri.EscapeDataString(sortDir.Trim())}");

        return GetAsync<PagedApiResponse<MeterListItemApiResponse>>(
            $"api/meters/paged?{string.Join("&", queryParts)}",
            cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<MeterReadingListItemApiResponse>>> GetMeterReadingsPagedAsync(
        int? userId = null,
        int? meterId = null,
        int? zoneId = null,
        DateOnly? from = null,
        DateOnly? to = null,
        int page = 1,
        int pageSize = 10,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        var queryParts = new List<string>
        {
            $"page={Math.Max(1, page)}",
            $"pageSize={Math.Clamp(pageSize, 1, 100)}",
        };

        if (userId is > 0) queryParts.Add($"userId={userId.Value}");
        if (meterId is > 0) queryParts.Add($"meterId={meterId.Value}");
        if (zoneId is > 0) queryParts.Add($"zoneId={zoneId.Value}");
        if (from.HasValue) queryParts.Add($"from={from.Value:yyyy-MM-dd}");
        if (to.HasValue) queryParts.Add($"to={to.Value:yyyy-MM-dd}");
        if (!string.IsNullOrWhiteSpace(sortBy)) queryParts.Add($"sortBy={Uri.EscapeDataString(sortBy.Trim())}");
        if (!string.IsNullOrWhiteSpace(sortDir)) queryParts.Add($"sortDir={Uri.EscapeDataString(sortDir.Trim())}");

        return GetAsync<PagedApiResponse<MeterReadingListItemApiResponse>>(
            $"api/meterreadings/paged?{string.Join("&", queryParts)}",
            cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<NotificationListItemApiResponse>>> GetNotificationsPagedAsync(
        int? userId = null,
        bool? isRead = null,
        string? type = null,
        int page = 1,
        int pageSize = 10,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        var queryParts = new List<string>
        {
            $"page={Math.Max(1, page)}",
            $"pageSize={Math.Clamp(pageSize, 1, 100)}",
        };

        if (userId is > 0) queryParts.Add($"userId={userId.Value}");
        if (isRead.HasValue) queryParts.Add($"isRead={isRead.Value.ToString().ToLowerInvariant()}");
        if (!string.IsNullOrWhiteSpace(type)) queryParts.Add($"type={Uri.EscapeDataString(type.Trim())}");
        if (!string.IsNullOrWhiteSpace(sortBy)) queryParts.Add($"sortBy={Uri.EscapeDataString(sortBy.Trim())}");
        if (!string.IsNullOrWhiteSpace(sortDir)) queryParts.Add($"sortDir={Uri.EscapeDataString(sortDir.Trim())}");

        return GetAsync<PagedApiResponse<NotificationListItemApiResponse>>(
            $"api/notifications/paged?{string.Join("&", queryParts)}",
            cancellationToken);
    }

    public Task<ApiReadResult<UserNotificationPreferenceApiResponse>> GetUserNotificationPreferencesAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetAsync<UserNotificationPreferenceApiResponse>(
            $"api/users/{userId}/notification-preferences",
            cancellationToken);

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
