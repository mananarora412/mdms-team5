using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IAlertReadService
{
    Task<IReadOnlyList<AlertDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<AlertDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AlertDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<AlertListItemDto>>> GetPagedAsync(AlertPagedQuery query, CancellationToken cancellationToken = default);
}

public interface IAuditLogReadService
{
    Task<IReadOnlyList<AuditLogDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<AuditLogDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AuditLogDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<AuditLogListItemDto>>> GetPagedAsync(AuditLogPagedQuery query, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<IReadOnlyList<AuditLogListItemDto>>> GetAllFilteredAsync(AuditLogPagedQuery query, CancellationToken cancellationToken = default);
}

public interface IBillReadService
{
    Task<IReadOnlyList<BillDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<BillDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BillDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<BillListItemDto>>> GetPagedAsync(BillPagedQuery query, CancellationToken cancellationToken = default);
    Task<BillDetailDto?> GetDetailsAsync(int id, int? userId = null, int? zoneId = null, CancellationToken cancellationToken = default);
}

public interface IBillDayReadService
{
    Task<IReadOnlyList<BillDayDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<BillDayDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BillDayDto>> GetByBillAsync(int billId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<BillDayDto>>> GetPagedAsync(BillDayPagedQuery query, CancellationToken cancellationToken = default);
}

public interface IEnterpriseSettingReadService
{
    Task<IReadOnlyList<EnterpriseSettingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<EnterpriseSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<PagedResult<EnterpriseSettingDto>> GetPagedAsync(EnterpriseSettingPagedQuery query, CancellationToken cancellationToken = default);
}

public interface IMeterReadService
{
    Task<IReadOnlyList<MeterDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<MeterDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MeterDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MeterDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<MeterListItemDto>>> GetPagedAsync(MeterPagedQuery query, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<IReadOnlyList<MeterListItemDto>>> GetAllFilteredAsync(MeterPagedQuery query, CancellationToken cancellationToken = default);
    Task<MeterDetailDto?> GetDetailsAsync(int id, int? zoneId = null, int? userId = null, CancellationToken cancellationToken = default);
}

public interface IMeterReadingReadService
{
    Task<IReadOnlyList<MeterReadingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<MeterReadingDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MeterReadingDto>> GetByMeterAsync(int meterId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<MeterReadingListItemDto>>> GetPagedAsync(MeterReadingPagedQuery query, CancellationToken cancellationToken = default);
}

public interface INotificationReadService
{
    Task<IReadOnlyList<NotificationDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<NotificationDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NotificationDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<NotificationListItemDto>>> GetPagedAsync(NotificationPagedQuery query, CancellationToken cancellationToken = default);
}

public interface IUserReadService
{
    Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<UserDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<UserListItemDto>>> GetPagedAsync(UserPagedQuery query, CancellationToken cancellationToken = default);
    Task<UserDetailDto?> GetDetailsAsync(int id, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<UserNotificationPreferenceDto>> GetNotificationPreferencesAsync(int userId, CancellationToken cancellationToken = default);
}

public interface IZoneReadService
{
    Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ZoneDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<PagedResult<ZoneListItemDto>> GetPagedAsync(ZonePagedQuery query, CancellationToken cancellationToken = default);
    Task<ZoneDetailDto?> GetDetailsAsync(int id, CancellationToken cancellationToken = default);
}

public interface IZoneSettingReadService
{
    Task<IReadOnlyList<ZoneSettingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ZoneSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<ZoneSettingDto?> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ZoneSettingDetailDto>> GetAllDetailsAsync(CancellationToken cancellationToken = default);
    Task<ZoneSettingDetailDto?> GetDetailsByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<ScopedReadResult<PagedResult<ZoneSettingDto>>> GetPagedAsync(ZoneSettingPagedQuery query, CancellationToken cancellationToken = default);
}
