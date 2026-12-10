using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MDMS.Web.Services.ApiClient;

public sealed class MdmsApiClient(HttpClient httpClient) : IMdmsApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<ApiReadResult<UserProfileApiResponse>> GetMyProfileAsync(CancellationToken cancellationToken = default)
        => GetAsync<UserProfileApiResponse>("api/profile", cancellationToken);

    public Task<ApiReadResult<UserProfileApiResponse>> UpdateMyProfileAsync(UpdateProfileApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateProfileApiRequest, UserProfileApiResponse>(HttpMethod.Put, "api/profile", request, cancellationToken);

    public Task<ApiReadResult<ChangePasswordApiResponse>> ChangeMyPasswordAsync(ChangePasswordApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<ChangePasswordApiRequest, ChangePasswordApiResponse>(HttpMethod.Post, "api/profile/change-password", request, cancellationToken);

    public Task<ApiReadResult<UserNotificationPreferenceApiResponse>> GetMyNotificationPreferencesAsync(CancellationToken cancellationToken = default)
        => GetAsync<UserNotificationPreferenceApiResponse>("api/notifications/preferences", cancellationToken);

    public Task<ApiReadResult<UserNotificationPreferenceApiResponse>> UpdateMyNotificationPreferencesAsync(UpdateNotificationPreferenceApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateNotificationPreferenceApiRequest, UserNotificationPreferenceApiResponse>(HttpMethod.Put, "api/notifications/preferences", request, cancellationToken);

    public Task<ApiReadResult<SessionActivityApiResponse>> RecordSessionActivityAsync(CancellationToken cancellationToken = default)
        => SendJsonAsync<object, SessionActivityApiResponse>(HttpMethod.Post, "api/auth/activity", new { }, cancellationToken);

    public Task<ApiReadResult<ClientConfigurationApiResponse>> GetClientConfigurationAsync(CancellationToken cancellationToken = default)
        => GetAsync<ClientConfigurationApiResponse>("api/auth/context", cancellationToken);

    public Task<ApiReadResult<UserUiPreferencesApiResponse>> GetMyUiPreferencesAsync(CancellationToken cancellationToken = default)
        => GetAsync<UserUiPreferencesApiResponse>("api/profile/preferences", cancellationToken);

    public Task<ApiReadResult<UserUiPreferencesApiResponse>> UpdateMyUiPreferencesAsync(UpdateUserUiPreferencesApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateUserUiPreferencesApiRequest, UserUiPreferencesApiResponse>(HttpMethod.Put, "api/profile/preferences", request, cancellationToken);

    public Task<ApiReadResult<ZoneMutationApiResponse>> CreateZoneAsync(CreateZoneApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<ZoneMutationApiResponse>(HttpMethod.Post, "api/zones", request, cancellationToken);
    public Task<ApiReadResult<EnterpriseMapSummaryApiResponse>> GetEnterpriseMapSummaryAsync(CancellationToken cancellationToken = default)
        => GetAsync<EnterpriseMapSummaryApiResponse>("api/dashboards/enterprise/map", cancellationToken);
    public Task<ApiReadResult<ZoneMutationApiResponse>> UpdateZoneAsync(int zoneId, UpdateZoneApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<ZoneMutationApiResponse>(HttpMethod.Put, $"api/zones/{zoneId}", request, cancellationToken);
    public Task<ApiReadResult<ZoneDeactivationImpactApiResponse>> GetZoneDeactivationImpactAsync(int zoneId, CancellationToken cancellationToken = default)
        => GetAsync<ZoneDeactivationImpactApiResponse>($"api/zones/{zoneId}/deactivation-impact", cancellationToken);
    public Task<ApiReadResult<ZoneMutationApiResponse>> UpdateZoneStatusAsync(int zoneId, UpdateStatusApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<ZoneMutationApiResponse>(HttpMethod.Patch, $"api/zones/{zoneId}/status", request, cancellationToken);
    public Task<ApiReadResult<UserMutationApiResponse>> UpdateUserStatusAsync(int userId, UpdateStatusApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<UserMutationApiResponse>(HttpMethod.Patch, $"api/users/{userId}/status", request, cancellationToken);
    public Task<ApiReadResult<MeterMutationApiResponse>> UpdateMeterStatusAsync(int meterId, UpdateStatusApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<MeterMutationApiResponse>(HttpMethod.Patch, $"api/meters/{meterId}/status", request, cancellationToken);

    private async Task<ApiReadResult<T>> SendJsonAsync<T>(HttpMethod method, string route, object requestBody, CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, route) { Content = JsonContent.Create(requestBody, options: JsonOptions) };
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode) return await ApiErrorParser.ParseErrorAsync<T>(response, cancellationToken);
            var value = await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken);
            return value is null ? ApiReadResult<T>.Failure("The backend returned an empty response.") : ApiReadResult<T>.Success(value);
        }
        catch (HttpRequestException) { return ApiReadResult<T>.Failure("The backend API could not be reached. Check that it is running."); }
        catch (JsonException) { return ApiReadResult<T>.Failure("The backend returned data in an unexpected format."); }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested) { return ApiReadResult<T>.Failure("The backend request timed out."); }
    }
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

    public Task<ApiReadResult<ZoneDashboardApiResponse>> GetZoneDashboardAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
        => GetAsync<ZoneDashboardApiResponse>($"api/dashboards/zone?zoneId={zoneId}", cancellationToken);

    public Task<ApiReadResult<EndUserDashboardApiResponse>> GetEndUserDashboardAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetAsync<EndUserDashboardApiResponse>($"api/dashboards/end-user?userId={userId}", cancellationToken);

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
        var uri = new ApiQueryBuilder()
            .Add("scope", scope)
            .Add("scopeId", scopeId)
            .Add("meterId", meterId)
            .Add("timeRange", timeRange)
            .Add("granularity", granularity)
            .Add("from", from)
            .Add("to", to)
            .BuildUri("api/analytics/consumption");

        return GetAsync<ChartSeriesApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<UserStatusAnalyticsApiResponse>> GetUserStatusAnalyticsAsync(
        int? year = null,
        string? role = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("year", year)
            .Add("role", role)
            .BuildUri("api/analytics/user-status");

        return GetAsync<UserStatusAnalyticsApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<MeterLifecycleAnalyticsApiResponse>> GetMeterLifecycleAnalyticsAsync(
        int? year = null,
        int? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("year", year)
            .Add("zoneId", zoneId)
            .BuildUri("api/analytics/meter-status");

        return GetAsync<MeterLifecycleAnalyticsApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<ZoneComparisonReportApiResponse>> GetZoneComparisonReportAsync(
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("timeRange", timeRange)
            .Add("from", from)
            .Add("to", to)
            .BuildUri("api/reports/zone-comparison");

        return GetAsync<ZoneComparisonReportApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<EnterpriseHeatmapApiResponse>> GetEnterpriseConsumptionHeatmapAsync(
        string period = "Month",
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("period", period)
            .BuildUri("api/analytics/enterprise/heatmap");

        return GetAsync<EnterpriseHeatmapApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<ApiFileDownload>> ExportZoneComparisonReportAsync(
        string? timeRange = null,
        DateOnly? from = null,
        DateOnly? to = null,
        string format = "csv",
        int? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var normalizedFormat = string.Equals(format?.Trim(), "pdf", StringComparison.OrdinalIgnoreCase) ? "pdf" : "csv";
        var uri = new ApiQueryBuilder()
            .Add("timeRange", timeRange)
            .Add("from", from)
            .Add("to", to)
            .Add("zoneId", zoneId)
            .Add("format", normalizedFormat)
            .BuildUri("api/reports/zone-comparison/export");

        var contentType = normalizedFormat == "pdf" ? "application/pdf" : "text/csv; charset=utf-8";
        return DownloadFileAsync(uri, contentType, $"zone-comparison-{timeRange ?? "month"}.{normalizedFormat}", cancellationToken);
    }

    public Task<ApiReadResult<ZoneUsageReportApiResponse>> GetZoneUsageReportAsync(
        int zoneId,
        DateOnly? from = null,
        DateOnly? to = null,
        int? meterId = null,
        int page = 1,
        int pageSize = 10,
        string? sortBy = null,
        string? sortDir = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("zoneId", zoneId)
            .Add("from", from)
            .Add("to", to)
            .Add("meterId", meterId)
            .Add("page", page)
            .Add("pageSize", pageSize)
            .Add("sortBy", sortBy)
            .Add("sortDir", sortDir)
            .BuildUri("api/reports/zone-usage");

        return GetAsync<ZoneUsageReportApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<ApiFileDownload>> ExportZoneUsageReportAsync(
        int zoneId,
        DateOnly? from = null,
        DateOnly? to = null,
        int? meterId = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        string format = "csv",
        CancellationToken cancellationToken = default)
    {
        var normalizedFormat = string.Equals(format?.Trim(), "pdf", StringComparison.OrdinalIgnoreCase)
            ? "pdf"
            : "csv";

        var uri = new ApiQueryBuilder()
            .Add("zoneId", zoneId)
            .Add("from", from)
            .Add("to", to)
            .Add("meterId", meterId)
            .Add("search", search)
            .Add("sortBy", sortBy)
            .Add("sortDir", sortDir)
            .Add("format", normalizedFormat)
            .BuildUri("api/reports/zone-usage/export");

        var contentType = normalizedFormat == "pdf"
            ? "application/pdf"
            : "text/csv; charset=utf-8";

        return DownloadFileAsync(uri, contentType, $"zone-usage-report.{normalizedFormat}", cancellationToken);
    }

    public Task<ApiReadResult<ApiFileDownload>> ExportMeterUsageReportAsync(
        int meterId,
        DateOnly? from = null,
        DateOnly? to = null,
        string? search = null,
        string? sortBy = null,
        string? sortDir = null,
        string format = "csv",
        CancellationToken cancellationToken = default)
    {
        var normalizedFormat = string.Equals(format?.Trim(), "pdf", StringComparison.OrdinalIgnoreCase)
            ? "pdf"
            : "csv";

        var uri = new ApiQueryBuilder()
            .Add("meterId", meterId)
            .Add("from", from)
            .Add("to", to)
            .Add("search", search)
            .Add("sortBy", sortBy)
            .Add("sortDir", sortDir)
            .Add("format", normalizedFormat)
            .BuildUri("api/reports/meter-usage/export");

        var contentType = normalizedFormat == "pdf"
            ? "application/pdf"
            : "text/csv; charset=utf-8";

        return DownloadFileAsync(uri, contentType, $"meter-{meterId}-usage-report.{normalizedFormat}", cancellationToken);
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

    public Task<ApiReadResult<EnterpriseSettingApiResponse>> GetCurrentEnterpriseSettingAsync(
        CancellationToken cancellationToken = default)
        => GetAsync<EnterpriseSettingApiResponse>("api/enterprisesettings/current", cancellationToken);

    public Task<ApiReadResult<EnterpriseSettingApiResponse>> UpdateEnterpriseSettingAsync(
        UpdateEnterpriseSettingApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateEnterpriseSettingApiRequest, EnterpriseSettingApiResponse>(
            HttpMethod.Put,
            "api/enterprisesettings",
            request,
            cancellationToken);

    public Task<ApiReadResult<RolePermissionMatrixApiResponse>> GetRolePermissionMatrixAsync(CancellationToken cancellationToken = default)
        => GetAsync<RolePermissionMatrixApiResponse>("api/enterprisesettings/permissions", cancellationToken);

    public Task<ApiReadResult<RolePermissionMatrixApiResponse>> UpdateRolePermissionMatrixAsync(UpdateRolePermissionsApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateRolePermissionsApiRequest, RolePermissionMatrixApiResponse>(HttpMethod.Put, "api/enterprisesettings/permissions", request, cancellationToken);

    public Task<ApiReadResult<EnterpriseSettingApiResponse>> GetEnterpriseSettingAsync(
        int settingId,
        CancellationToken cancellationToken = default)
        => GetAsync<EnterpriseSettingApiResponse>($"api/enterprisesettings/{settingId}", cancellationToken);

    public Task<ApiReadResult<PagedApiResponse<ZoneListItemApiResponse>>> GetZonesPagedAsync(
        ZonePagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("status", query?.Status)
            .BuildUri("api/zones/paged");

        return GetAsync<PagedApiResponse<ZoneListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<ZoneDetailApiResponse>> GetZoneDetailsAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
        => GetAsync<ZoneDetailApiResponse>($"api/zones/{zoneId}/details", cancellationToken);

    public Task<ApiReadResult<PagedApiResponse<UserListItemApiResponse>>> GetUsersPagedAsync(
        UserPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("zoneId", query?.ZoneId)
            .Add("role", query?.Role)
            .Add("status", query?.Status)
            .BuildUri("api/users/paged");

        return GetAsync<PagedApiResponse<UserListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<UserDetailApiResponse>> GetUserDetailsAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetAsync<UserDetailApiResponse>($"api/users/{userId}/details", cancellationToken);

    public Task<ApiReadResult<PagedApiResponse<MeterListItemApiResponse>>> GetMetersPagedAsync(
        MeterPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("zoneId", query?.ZoneId)
            .Add("userId", query?.UserId)
            .Add("status", query?.Status)
            .Add("tariffCategory", query?.TariffCategory)
            .BuildUri("api/meters/paged");

        return GetAsync<PagedApiResponse<MeterListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<MeterDetailApiResponse>> GetMeterDetailsAsync(
        int meterId,
        int? zoneId = null,
        int? userId = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("zoneId", zoneId)
            .Add("userId", userId)
            .BuildUri($"api/meters/{meterId}/details");

        return GetAsync<MeterDetailApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<BillListItemApiResponse>>> GetBillsPagedAsync(
        BillPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("userId", query?.UserId)
            .Add("zoneId", query?.ZoneId)
            .Add("meterId", query?.MeterId)
            .Add("status", query?.Status)
            .Add("from", query?.From)
            .Add("to", query?.To)
            .BuildUri("api/bills/paged");

        return GetAsync<PagedApiResponse<BillListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<GenerateBillsApiResponse>> GenerateBillsAsync(GenerateBillsApiRequest request, CancellationToken cancellationToken = default)
        => SendJsonAsync<GenerateBillsApiRequest, GenerateBillsApiResponse>(HttpMethod.Post, "api/billing/generate", request, cancellationToken);

    public Task<ApiReadResult<BillDetailApiResponse>> GetBillDetailsAsync(
        int billId,
        int? userId = null,
        int? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("userId", userId)
            .Add("zoneId", zoneId)
            .BuildUri($"api/bills/{billId}/details");

        return GetAsync<BillDetailApiResponse>(uri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<MeterReadingListItemApiResponse>>> GetMeterReadingsPagedAsync(
        MeterReadingPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("meterId", query?.MeterId)
            .Add("userId", query?.UserId)
            .Add("zoneId", query?.ZoneId)
            .Add("source", query?.Source)
            .Add("from", query?.From)
            .Add("to", query?.To)
            .BuildUri("api/meterreadings/paged");

        return GetAsync<PagedApiResponse<MeterReadingListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<BulkMeterCommandSubmissionApiResponse>> SubmitBulkMeterCommandAsync(
        SubmitBulkMeterCommandApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<SubmitBulkMeterCommandApiRequest, BulkMeterCommandSubmissionApiResponse>(
            HttpMethod.Post, "api/meter-commands/bulk", request, cancellationToken);

    public Task<ApiReadResult<PagedApiResponse<BulkMeterCommandRequestApiResponse>>> GetBulkMeterCommandsPagedAsync(
        BulkMeterCommandPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("commandType", query?.CommandType)
            .Add("status", query?.Status)
            .Add("zoneId", query?.ZoneId)
            .BuildUri("api/meter-commands/paged");
        return GetAsync<PagedApiResponse<BulkMeterCommandRequestApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<BulkMeterCommandSummaryApiResponse>> GetBulkMeterCommandSummaryAsync(
        long requestId,
        CancellationToken cancellationToken = default)
        => GetAsync<BulkMeterCommandSummaryApiResponse>($"api/meter-commands/{requestId}", cancellationToken);

    public Task<ApiReadResult<PagedApiResponse<MeterCommandApiResponse>>> GetMeterCommandsPagedAsync(
        long requestId,
        MeterCommandPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("status", query?.Status)
            .BuildUri($"api/meter-commands/{requestId}/commands");
        return GetAsync<PagedApiResponse<MeterCommandApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<AlertListItemApiResponse>>> GetAlertsPagedAsync(
        AlertPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("zoneId", query?.ZoneId)
            .Add("meterId", query?.MeterId)
            .Add("severity", query?.Severity)
            .Add("ruleType", query?.RuleType)
            .Add("status", query?.Status)
            .Add("from", query?.From)
            .Add("to", query?.To)
            .BuildUri("api/alerts/paged");

        return GetAsync<PagedApiResponse<AlertListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<NotificationListItemApiResponse>>> GetNotificationsPagedAsync(
        NotificationPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("userId", query?.UserId)
            .Add("type", query?.Type)
            .Add("isRead", query?.IsRead)
            .Add("from", query?.From)
            .Add("to", query?.To)
            .BuildUri("api/notifications/paged");

        return GetAsync<PagedApiResponse<NotificationListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<NotificationDeliveryApiResponse>>> GetNotificationDeliveriesPagedAsync(
        NotificationDeliveryPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("userId", query?.UserId)
            .Add("notificationType", query?.NotificationType)
            .Add("channel", query?.Channel)
            .Add("status", query?.Status)
            .BuildUri("api/notifications/deliveries/paged");

        return GetAsync<PagedApiResponse<NotificationDeliveryApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<PagedApiResponse<AuditLogListItemApiResponse>>> GetAuditLogsPagedAsync(
        AuditLogPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("userId", query?.UserId)
            .Add("status", query?.Status)
            .Add("action", query?.Action)
            .Add("resource", query?.Resource)
            .Add("from", query?.From)
            .Add("to", query?.To)
            .BuildUri("api/auditlogs/paged");

        return GetAsync<PagedApiResponse<AuditLogListItemApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<ApiFileDownload>> ExportAuditLogsAsync(
        AuditLogPagedApiQuery? query = null,
        string format = "csv",
        CancellationToken cancellationToken = default)
    {
        var normalizedFormat = string.Equals(format?.Trim(), "pdf", StringComparison.OrdinalIgnoreCase) ? "pdf" : "csv";
        var uri = new ApiQueryBuilder()
            .Add("userId", query?.UserId)
            .Add("status", query?.Status)
            .Add("action", query?.Action)
            .Add("resource", query?.Resource)
            .Add("from", query?.From)
            .Add("to", query?.To)
            .Add("search", query?.Search)
            .Add("sortBy", query?.SortBy)
            .Add("sortDir", query?.SortDir)
            .Add("format", normalizedFormat)
            .BuildUri("api/auditlogs/export");
        var contentType = normalizedFormat == "pdf" ? "application/pdf" : "text/csv; charset=utf-8";
        return DownloadFileAsync(uri, contentType, $"audit-logs-export.{normalizedFormat}", cancellationToken);
    }

    public Task<ApiReadResult<IReadOnlyList<ZoneSettingDetailApiResponse>>> GetZoneSettingsDetailsAsync(
        CancellationToken cancellationToken = default)
        => GetListAsync<ZoneSettingDetailApiResponse>(
            "api/zonesettings/details",
            "The backend returned no zone settings.",
            cancellationToken);

    public Task<ApiReadResult<ZoneSettingDetailApiResponse>> GetZoneSettingDetailsByZoneAsync(
        int zoneId,
        CancellationToken cancellationToken = default)
        => GetAsync<ZoneSettingDetailApiResponse>($"api/zonesettings/zone/{zoneId}/details", cancellationToken);

    public Task<ApiReadResult<UserNotificationPreferenceApiResponse>> GetUserNotificationPreferencesAsync(
        int userId,
        CancellationToken cancellationToken = default)
        => GetAsync<UserNotificationPreferenceApiResponse>($"api/users/{userId}/notification-preferences", cancellationToken);

    public Task<ApiReadResult<ApiFileDownload>> DownloadBillPdfAsync(
        int billId,
        CancellationToken cancellationToken = default)
        => DownloadFileAsync($"api/bills/{billId}/pdf", "application/pdf", $"bill-{billId}.pdf", cancellationToken);

    public Task<ApiReadResult<PaymentOrderApiResponse>> CreatePaymentOrderAsync(
        int billId,
        CreatePaymentOrderApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<CreatePaymentOrderApiRequest, PaymentOrderApiResponse>(
            HttpMethod.Post,
            $"api/bills/{billId}/payments/order",
            request,
            cancellationToken);

    public Task<ApiReadResult<PaymentResultApiResponse>> ExecuteMockPaymentAsync(
        int billId,
        ExecuteMockPaymentApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<ExecuteMockPaymentApiRequest, PaymentResultApiResponse>(
            HttpMethod.Post,
            $"api/bills/{billId}/payments/mock",
            request,
            cancellationToken);

    public Task<ApiReadResult<PaymentResultApiResponse>> VerifyRazorpayPaymentAsync(
        VerifyRazorpayPaymentApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<VerifyRazorpayPaymentApiRequest, PaymentResultApiResponse>(
            HttpMethod.Post,
            "api/payments/razorpay/verify",
            request,
            cancellationToken);

    public Task<ApiReadResult<PagedApiResponse<PaymentTransactionApiResponse>>> GetPaymentsPagedAsync(
        PaymentPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .AddPaged(query)
            .Add("userId", query?.UserId)
            .Add("zoneId", query?.ZoneId)
            .Add("billId", query?.BillId)
            .Add("status", query?.Status)
            .Add("provider", query?.Provider)
            .Add("from", query?.From)
            .Add("to", query?.To)
            .BuildUri("api/payments/paged");

        return GetAsync<PagedApiResponse<PaymentTransactionApiResponse>>(uri, cancellationToken);
    }

    public Task<ApiReadResult<PaymentReceiptMetadataApiResponse>> GetPaymentReceiptMetadataAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default)
        => GetAsync<PaymentReceiptMetadataApiResponse>(
            $"api/payments/{paymentTransactionId}/receipt/metadata",
            cancellationToken);

    public Task<ApiReadResult<ApiFileDownload>> DownloadPaymentReceiptPdfAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default)
        => DownloadFileAsync(
            $"api/payments/{paymentTransactionId}/receipt",
            "application/pdf",
            $"payment-receipt-{paymentTransactionId}.pdf",
            cancellationToken);

    private async Task<ApiReadResult<ApiFileDownload>> DownloadFileAsync(
        string relativeUri,
        string defaultContentType,
        string fallbackFileName,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.GetAsync(relativeUri, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<ApiFileDownload>(response, cancellationToken);
            }

            var content = await response.Content.ReadAsByteArrayAsync(cancellationToken);
            var contentType = response.Content.Headers.ContentType?.ToString() ?? defaultContentType;
            var rawFileName =
                response.Content.Headers.ContentDisposition?.FileNameStar
                ?? response.Content.Headers.ContentDisposition?.FileName
                ?? fallbackFileName;
            var sanitizedFileName = Path.GetFileName(rawFileName.Trim().Trim('"'));
            if (string.IsNullOrWhiteSpace(sanitizedFileName))
            {
                sanitizedFileName = fallbackFileName;
            }

            return ApiReadResult<ApiFileDownload>.Success(
                new ApiFileDownload(content, contentType, sanitizedFileName));
        }
        catch (HttpRequestException)
        {
            return ApiReadResult<ApiFileDownload>.Failure(
                "The backend API could not be reached. Check that it is running and try again.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiReadResult<ApiFileDownload>.Failure(
                "The backend request timed out. Try again in a moment.");
        }
    }

    public Task<ApiReadResult<UnreadCountApiResponse>> GetUnreadNotificationCountAsync(
        CancellationToken cancellationToken = default)
        => GetAsync<UnreadCountApiResponse>("api/notifications/unread-count", cancellationToken);

    public Task<ApiReadResult<NotificationActionApiResponse>> MarkNotificationReadAsync(
        int notificationId,
        CancellationToken cancellationToken = default)
        => PatchAsync<NotificationActionApiResponse>($"api/notifications/{notificationId}/read", cancellationToken);

    public Task<ApiReadResult<MarkAllNotificationsReadApiResponse>> MarkAllNotificationsReadAsync(
        CancellationToken cancellationToken = default)
        => PatchAsync<MarkAllNotificationsReadApiResponse>("api/notifications/read-all", cancellationToken);

    public Task<ApiReadResult<UserMutationApiResponse>> CreateUserAsync(
        CreateUserApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<CreateUserApiRequest, UserMutationApiResponse>(
            HttpMethod.Post,
            "api/users",
            request,
            cancellationToken);

    public Task<ApiReadResult<UserMutationApiResponse>> UpdateUserAsync(
        int userId,
        UpdateUserApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateUserApiRequest, UserMutationApiResponse>(
            HttpMethod.Put,
            $"api/users/{userId}",
            request,
            cancellationToken);

    public Task<ApiReadResult<UserMutationApiResponse>> UpdateUserStatusAsync(
        int userId,
        UpdateUserStatusApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateUserStatusApiRequest, UserMutationApiResponse>(
            HttpMethod.Patch,
            $"api/users/{userId}/status",
            request,
            cancellationToken);

    public Task<ApiReadResult<UserMutationApiResponse>> ResendUserSetupAsync(
        int userId,
        ResendSetupApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<ResendSetupApiRequest, UserMutationApiResponse>(
            HttpMethod.Post,
            $"api/users/{userId}/resend-setup",
            request,
            cancellationToken);

    public Task<ApiReadResult<MeterApiResponse>> CreateMeterAsync(
        CreateMeterApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<CreateMeterApiRequest, MeterApiResponse>(
            HttpMethod.Post,
            "api/meters",
            request,
            cancellationToken);

    public Task<ApiReadResult<MeterApiResponse>> UpdateMeterAsync(
        int meterId,
        UpdateMeterApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateMeterApiRequest, MeterApiResponse>(
            HttpMethod.Put,
            $"api/meters/{meterId}",
            request,
            cancellationToken);

    public Task<ApiReadResult<MeterApiResponse>> UpdateMeterStatusAsync(
        int meterId,
        UpdateMeterStatusApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateMeterStatusApiRequest, MeterApiResponse>(
            HttpMethod.Patch,
            $"api/meters/{meterId}/status",
            request,
            cancellationToken);

    public Task<ApiReadResult<ApiFileDownload>> DownloadCustomerTemplateAsync(
        CancellationToken cancellationToken = default)
        => DownloadFileAsync(
            "api/imports/customers/template",
            "text/csv; charset=utf-8",
            "customer-import-template.csv",
            cancellationToken);

    public Task<ApiReadResult<CustomerImportPreviewApiResponse>> PreviewCustomersCsvAsync(
        Stream fileStream,
        string fileName,
        string? contentType,
        CancellationToken cancellationToken = default)
        => PostCsvFileAsync<CustomerImportPreviewApiResponse>(
            "api/imports/customers/preview",
            fileStream,
            fileName,
            contentType,
            cancellationToken);

    public Task<ApiReadResult<ConfirmCustomerImportApiResponse>> ConfirmCustomersImportAsync(
        ConfirmCustomerImportApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<ConfirmCustomerImportApiRequest, ConfirmCustomerImportApiResponse>(
            HttpMethod.Post,
            "api/imports/customers/confirm",
            request,
            cancellationToken);

    public Task<ApiReadResult<ApiFileDownload>> DownloadMeterTemplateAsync(
        CancellationToken cancellationToken = default)
        => DownloadFileAsync(
            "api/imports/meters/template",
            "text/csv; charset=utf-8",
            "meter-import-template.csv",
            cancellationToken);

    public Task<ApiReadResult<MeterImportPreviewApiResponse>> PreviewMetersCsvAsync(
        Stream fileStream,
        string fileName,
        string? contentType,
        CancellationToken cancellationToken = default)
        => PostCsvFileAsync<MeterImportPreviewApiResponse>(
            "api/imports/meters/preview",
            fileStream,
            fileName,
            contentType,
            cancellationToken);

    public Task<ApiReadResult<ConfirmMeterImportApiResponse>> ConfirmMetersImportAsync(
        ConfirmMeterImportApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<ConfirmMeterImportApiRequest, ConfirmMeterImportApiResponse>(
            HttpMethod.Post,
            "api/imports/meters/confirm",
            request,
            cancellationToken);

    public Task<ApiReadResult<ApiFileDownload>> ExportMetersCsvAsync(
        MeterPagedApiQuery? query = null,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("search", query?.Search)
            .Add("sortBy", query?.SortBy)
            .Add("sortDir", query?.SortDir)
            .Add("zoneId", query?.ZoneId)
            .Add("userId", query?.UserId)
            .Add("status", query?.Status)
            .Add("tariffCategory", query?.TariffCategory)
            .BuildUri("api/meters/export");

        return DownloadFileAsync(uri, "text/csv; charset=utf-8", "meters-export.csv", cancellationToken);
    }

    public Task<ApiReadResult<BulkMeterDeactivationApiResponse>> BulkDeactivateMetersAsync(
        BulkDeactivateMetersApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<BulkDeactivateMetersApiRequest, BulkMeterDeactivationApiResponse>(
            HttpMethod.Post,
            "api/meters/bulk-deactivate",
            request,
            cancellationToken);

    public Task<ApiReadResult<IReadOnlyList<NotificationApiResponse>>> GetLatestNotificationsAsync(
        int limit = 10,
        CancellationToken cancellationToken = default)
    {
        var uri = new ApiQueryBuilder()
            .Add("limit", Math.Clamp(limit, 1, 50))
            .BuildUri("api/notifications/latest");

        return GetListAsync<NotificationApiResponse>(
            uri,
            "The backend returned no notifications.",
            cancellationToken);
    }

    public Task<ApiReadResult<ZoneSettingApiResponse>> UpdateZoneSettingAsync(
        int zoneId,
        UpdateZoneSettingApiRequest request,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateZoneSettingApiRequest, ZoneSettingApiResponse>(
            HttpMethod.Put,
            $"api/zonesettings/zone/{zoneId}",
            request,
            cancellationToken);

    public Task<ApiReadResult<AlertApiResponse>> AcknowledgeAlertAsync(
        int alertId,
        UpdateAlertStatusApiRequest? request = null,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateAlertStatusApiRequest, AlertApiResponse>(
            HttpMethod.Patch,
            $"api/alerts/{alertId}/acknowledge",
            request ?? new UpdateAlertStatusApiRequest("Acknowledged"),
            cancellationToken);

    public Task<ApiReadResult<AlertApiResponse>> ResolveAlertAsync(
        int alertId,
        UpdateAlertStatusApiRequest? request = null,
        CancellationToken cancellationToken = default)
        => SendJsonAsync<UpdateAlertStatusApiRequest, AlertApiResponse>(
            HttpMethod.Patch,
            $"api/alerts/{alertId}/resolve",
            request ?? new UpdateAlertStatusApiRequest("Resolved"),
            cancellationToken);

    private async Task<ApiReadResult<TResponse>> PostCsvFileAsync<TResponse>(
        string relativeUri,
        Stream fileStream,
        string fileName,
        string? contentType,
        CancellationToken cancellationToken)
    {
        try
        {
            using var formContent = new MultipartFormDataContent();
            using var streamContent = new StreamContent(fileStream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue(
                string.IsNullOrWhiteSpace(contentType) ? "text/csv" : contentType);
            formContent.Add(streamContent, "file", Path.GetFileName(fileName));

            using var response = await httpClient.PostAsync(relativeUri, formContent, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<TResponse>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions, cancellationToken);
            return value is null
                ? ApiReadResult<TResponse>.Failure("The backend returned an empty response.")
                : ApiReadResult<TResponse>.Success(value);
        }
        catch (HttpRequestException)
        {
            return ApiReadResult<TResponse>.Failure(
                "The backend API could not be reached. Check that it is running and try again.");
        }
        catch (JsonException)
        {
            return ApiReadResult<TResponse>.Failure(
                "The backend returned data in an unexpected format.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiReadResult<TResponse>.Failure(
                "The backend request timed out. Try again in a moment.");
        }
    }

    private async Task<ApiReadResult<TResponse>> SendJsonAsync<TRequest, TResponse>(
        HttpMethod method,
        string relativeUri,
        TRequest payload,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(method, relativeUri)
            {
                Content = JsonContent.Create(payload, options: JsonOptions)
            };
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<TResponse>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<TResponse>(
                JsonOptions,
                cancellationToken);

            return value is null
                ? ApiReadResult<TResponse>.Failure("The backend returned an empty response.")
                : ApiReadResult<TResponse>.Success(value);
        }
        catch (HttpRequestException)
        {
            return ApiReadResult<TResponse>.Failure(
                "The backend API could not be reached. Check that it is running and try again.");
        }
        catch (JsonException)
        {
            return ApiReadResult<TResponse>.Failure(
                "The backend returned data in an unexpected format.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiReadResult<TResponse>.Failure(
                "The backend request timed out. Try again in a moment.");
        }
    }

    private async Task<ApiReadResult<T>> PatchAsync<T>(
        string relativeUri,
        CancellationToken cancellationToken)
    {
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Patch, relativeUri);
            using var response = await httpClient.SendAsync(request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<T>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(
                JsonOptions,
                cancellationToken);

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

    private async Task<ApiReadResult<IReadOnlyList<T>>> GetListAsync<T>(
        string relativeUri,
        string emptyErrorMessage,
        CancellationToken cancellationToken)
    {
        var result = await GetAsync<List<T>>(relativeUri, cancellationToken);
        return result.IsSuccess && result.Value is not null
            ? ApiReadResult<IReadOnlyList<T>>.Success(result.Value)
            : ApiReadResult<IReadOnlyList<T>>.Failure(
                result.ErrorMessage ?? emptyErrorMessage,
                result.StatusCode,
                result.ErrorCode,
                result.ValidationErrors);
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
                return await ApiErrorParser.ParseErrorAsync<T>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<T>(
                JsonOptions,
                cancellationToken);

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
