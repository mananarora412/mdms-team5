using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IAlertReadService
{
    Task<IReadOnlyList<AlertDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<AlertDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AlertDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
}

public interface IAuditLogReadService
{
    Task<IReadOnlyList<AuditLogDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<AuditLogDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AuditLogDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
}

public interface IBillReadService
{
    Task<IReadOnlyList<BillDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<BillDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BillDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
}

public interface IBillDayReadService
{
    Task<IReadOnlyList<BillDayDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<BillDayDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<BillDayDto>> GetByBillAsync(int billId, CancellationToken cancellationToken = default);
}

public interface IEnterpriseSettingReadService
{
    Task<IReadOnlyList<EnterpriseSettingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<EnterpriseSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}

public interface IMeterReadService
{
    Task<IReadOnlyList<MeterDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<MeterDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MeterDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MeterDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
}

public interface IMeterReadingReadService
{
    Task<IReadOnlyList<MeterReadingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<MeterReadingDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<MeterReadingDto>> GetByMeterAsync(int meterId, CancellationToken cancellationToken = default);
}

public interface INotificationReadService
{
    Task<IReadOnlyList<NotificationDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<NotificationDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NotificationDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default);
}

public interface IUserReadService
{
    Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<UserDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<UserDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
}

public interface IZoneReadService
{
    Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ZoneDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
}

public interface IZoneSettingReadService
{
    Task<IReadOnlyList<ZoneSettingDto>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<ZoneSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default);
    Task<ZoneSettingDto?> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default);
}
