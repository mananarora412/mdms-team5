using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface ICorePagedReadService
{
    Task<PagedResult<ZoneListItemDto>> GetZonesAsync(CorePagedQuery query, CancellationToken ct);
    Task<ZoneListItemDto?> GetZoneDetailsAsync(int id, CancellationToken ct);
    Task<PagedResult<UserListItemDto>> GetUsersAsync(CorePagedQuery query, CancellationToken ct);
    Task<UserListItemDto?> GetUserDetailsAsync(int id, CancellationToken ct);
    Task<PagedResult<MeterListItemDto>> GetMetersAsync(CorePagedQuery query, CancellationToken ct);
    Task<MeterListItemDto?> GetMeterDetailsAsync(int id, CancellationToken ct);
    Task<PagedResult<BillListItemDto>> GetBillsAsync(CorePagedQuery query, CancellationToken ct);
    Task<BillDetailDto?> GetBillDetailsAsync(int id, CancellationToken ct);
    Task<PagedResult<BillDayDto>> GetBillDaysAsync(CorePagedQuery query, CancellationToken ct);
    Task<PagedResult<MeterReadingDetailDto>> GetReadingsAsync(CorePagedQuery query, CancellationToken ct);
    Task<PagedResult<AlertListItemDto>> GetAlertsAsync(CorePagedQuery query, CancellationToken ct);
    Task<PagedResult<NotificationDto>> GetNotificationsAsync(CorePagedQuery query, CancellationToken ct);
    Task<PagedResult<AuditLogListItemDto>> GetAuditLogsAsync(CorePagedQuery query, CancellationToken ct);
    Task<PagedResult<ZoneSettingDto>> GetZoneSettingsAsync(CorePagedQuery query, CancellationToken ct);
    Task<PagedResult<EnterpriseSettingDto>> GetEnterpriseSettingsAsync(CorePagedQuery query, CancellationToken ct);
    Task<UserNotificationPreferenceDto?> GetNotificationPreferencesAsync(int userId, CancellationToken ct);
}
