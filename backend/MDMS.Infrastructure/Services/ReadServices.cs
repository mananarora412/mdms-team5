using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class AlertReadService(MdmsDbContext context) : IAlertReadService
{
    public async Task<IReadOnlyList<AlertDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.Alerts
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AlertDto(a.AlertId, a.ZoneId, a.MeterId, a.Title, a.Description, a.Severity, a.Status, a.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<AlertDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.Alerts
            .AsNoTracking()
            .Where(a => a.AlertId == id)
            .Select(a => new AlertDto(a.AlertId, a.ZoneId, a.MeterId, a.Title, a.Description, a.Severity, a.Status, a.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AlertDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default) =>
        await context.Alerts
            .AsNoTracking()
            .Where(a => a.ZoneId == zoneId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new AlertDto(a.AlertId, a.ZoneId, a.MeterId, a.Title, a.Description, a.Severity, a.Status, a.CreatedAt))
            .ToListAsync(cancellationToken);
}

public sealed class AuditLogReadService(MdmsDbContext context) : IAuditLogReadService
{
    public async Task<IReadOnlyList<AuditLogDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.Timestamp)
            .Select(a => new AuditLogDto(a.LogId, a.UserId, a.Action, a.Resource, a.Status, a.Timestamp))
            .ToListAsync(cancellationToken);

    public async Task<AuditLogDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        await context.AuditLogs
            .AsNoTracking()
            .Where(a => a.LogId == id)
            .Select(a => new AuditLogDto(a.LogId, a.UserId, a.Action, a.Resource, a.Status, a.Timestamp))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<AuditLogDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.AuditLogs
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.Timestamp)
            .Select(a => new AuditLogDto(a.LogId, a.UserId, a.Action, a.Resource, a.Status, a.Timestamp))
            .ToListAsync(cancellationToken);
}

public sealed class BillReadService(MdmsDbContext context) : IBillReadService
{
    public async Task<IReadOnlyList<BillDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.Bills
            .AsNoTracking()
            .Select(b => new BillDto(b.BillId, b.UserId, b.BillingMonth, b.TotalAmount, b.DueDate, b.Status, b.PaidOn, b.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<BillDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.Bills
            .AsNoTracking()
            .Where(b => b.BillId == id)
            .Select(b => new BillDto(b.BillId, b.UserId, b.BillingMonth, b.TotalAmount, b.DueDate, b.Status, b.PaidOn, b.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BillDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.Bills
            .AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BillingMonth)
            .Select(b => new BillDto(b.BillId, b.UserId, b.BillingMonth, b.TotalAmount, b.DueDate, b.Status, b.PaidOn, b.CreatedAt))
            .ToListAsync(cancellationToken);
}

public sealed class BillDayReadService(MdmsDbContext context) : IBillDayReadService
{
    public async Task<IReadOnlyList<BillDayDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.BillDays
            .AsNoTracking()
            .Select(b => new BillDayDto(b.BillDayId, b.BillId, b.ReadingDate, b.MeterReading, b.Consumption, b.Cost))
            .ToListAsync(cancellationToken);

    public async Task<BillDayDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.BillDays
            .AsNoTracking()
            .Where(b => b.BillDayId == id)
            .Select(b => new BillDayDto(b.BillDayId, b.BillId, b.ReadingDate, b.MeterReading, b.Consumption, b.Cost))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<BillDayDto>> GetByBillAsync(int billId, CancellationToken cancellationToken = default) =>
        await context.BillDays
            .AsNoTracking()
            .Where(b => b.BillId == billId)
            .OrderBy(b => b.ReadingDate)
            .Select(b => new BillDayDto(b.BillDayId, b.BillId, b.ReadingDate, b.MeterReading, b.Consumption, b.Cost))
            .ToListAsync(cancellationToken);
}

public sealed class EnterpriseSettingReadService(MdmsDbContext context) : IEnterpriseSettingReadService
{
    public async Task<IReadOnlyList<EnterpriseSettingDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.EnterpriseSettings
            .AsNoTracking()
            .Select(s => new EnterpriseSettingDto(s.SettingId, s.DataRetentionPeriod, s.AutoLogoutTimer, s.AuditLogRetention, s.TimeZone, s.DefaultLanguage, s.Currency, s.EmailNotifications, s.Smsnotifications))
            .ToListAsync(cancellationToken);

    public async Task<EnterpriseSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.EnterpriseSettings
            .AsNoTracking()
            .Where(s => s.SettingId == id)
            .Select(s => new EnterpriseSettingDto(s.SettingId, s.DataRetentionPeriod, s.AutoLogoutTimer, s.AuditLogRetention, s.TimeZone, s.DefaultLanguage, s.Currency, s.EmailNotifications, s.Smsnotifications))
            .FirstOrDefaultAsync(cancellationToken);
}

public sealed class MeterReadService(MdmsDbContext context) : IMeterReadService
{
    public async Task<IReadOnlyList<MeterDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.Meters
            .AsNoTracking()
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading))
            .ToListAsync(cancellationToken);

    public async Task<MeterDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.Meters
            .AsNoTracking()
            .Where(m => m.MeterId == id)
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MeterDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default) =>
        await context.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == zoneId)
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<MeterDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.Meters
            .AsNoTracking()
            .Where(m => m.OwnerUserId == userId)
            .Select(m => new MeterDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.ZoneId, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading))
            .ToListAsync(cancellationToken);
}

public sealed class MeterReadingReadService(MdmsDbContext context) : IMeterReadingReadService
{
    public async Task<IReadOnlyList<MeterReadingDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.MeterReadings
            .AsNoTracking()
            .OrderByDescending(r => r.ReadingTime)
            .Select(r => new MeterReadingDto(r.ReadingId, r.MeterId, r.ReadingTime, r.ReadingValue, r.Consumption))
            .ToListAsync(cancellationToken);

    public async Task<MeterReadingDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default) =>
        await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.ReadingId == id)
            .Select(r => new MeterReadingDto(r.ReadingId, r.MeterId, r.ReadingTime, r.ReadingValue, r.Consumption))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<MeterReadingDto>> GetByMeterAsync(int meterId, CancellationToken cancellationToken = default) =>
        await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.MeterId == meterId)
            .OrderBy(r => r.ReadingTime)
            .Select(r => new MeterReadingDto(r.ReadingId, r.MeterId, r.ReadingTime, r.ReadingValue, r.Consumption))
            .ToListAsync(cancellationToken);
}

public sealed class NotificationReadService(MdmsDbContext context) : INotificationReadService
{
    public async Task<IReadOnlyList<NotificationDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.Notifications
            .AsNoTracking()
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new NotificationDto(n.NotificationId, n.UserId, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<NotificationDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.Notifications
            .AsNoTracking()
            .Where(n => n.NotificationId == id)
            .Select(n => new NotificationDto(n.NotificationId, n.UserId, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<NotificationDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default) =>
        await context.Notifications
            .AsNoTracking()
            .Where(n => n.UserId == userId)
            .OrderByDescending(n => n.CreatedAt)
            .Select(n => new NotificationDto(n.NotificationId, n.UserId, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt))
            .ToListAsync(cancellationToken);
}

public sealed class UserReadService(MdmsDbContext context) : IUserReadService
{
    public async Task<IReadOnlyList<UserDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.Users
            .AsNoTracking()
            .Select(u => new UserDto(u.UserId, u.FullName, u.Email, u.Phone, u.Role, u.Status, u.ZoneId, u.CreatedAt))
            .ToListAsync(cancellationToken);

    public async Task<UserDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.Users
            .AsNoTracking()
            .Where(u => u.UserId == id)
            .Select(u => new UserDto(u.UserId, u.FullName, u.Email, u.Phone, u.Role, u.Status, u.ZoneId, u.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<UserDto>> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default) =>
        await context.Users
            .AsNoTracking()
            .Where(u => u.ZoneId == zoneId)
            .Select(u => new UserDto(u.UserId, u.FullName, u.Email, u.Phone, u.Role, u.Status, u.ZoneId, u.CreatedAt))
            .ToListAsync(cancellationToken);
}

public sealed class ZoneReadService(MdmsDbContext context) : IZoneReadService
{
    public async Task<IReadOnlyList<ZoneDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.Zones
            .AsNoTracking()
            .Select(z => new ZoneDto(z.ZoneId, z.ZoneName, z.Location, z.Pincode, z.Description, z.Status, z.CreatedAt, z.AdminUserId))
            .ToListAsync(cancellationToken);

    public async Task<ZoneDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == id)
            .Select(z => new ZoneDto(z.ZoneId, z.ZoneName, z.Location, z.Pincode, z.Description, z.Status, z.CreatedAt, z.AdminUserId))
            .FirstOrDefaultAsync(cancellationToken);
}

public sealed class ZoneSettingReadService(MdmsDbContext context) : IZoneSettingReadService
{
    public async Task<IReadOnlyList<ZoneSettingDto>> GetAllAsync(CancellationToken cancellationToken = default) =>
        await context.ZoneSettings
            .AsNoTracking()
            .Select(s => new ZoneSettingDto(s.SettingId, s.ZoneId, s.HighConsumptionThreshold, s.LowConsumptionThreshold, s.AbnormalReadingFrequency, s.InactiveMeterDuration, s.EmailNotifications, s.Smsnotifications))
            .ToListAsync(cancellationToken);

    public async Task<ZoneSettingDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) =>
        await context.ZoneSettings
            .AsNoTracking()
            .Where(s => s.SettingId == id)
            .Select(s => new ZoneSettingDto(s.SettingId, s.ZoneId, s.HighConsumptionThreshold, s.LowConsumptionThreshold, s.AbnormalReadingFrequency, s.InactiveMeterDuration, s.EmailNotifications, s.Smsnotifications))
            .FirstOrDefaultAsync(cancellationToken);

    public async Task<ZoneSettingDto?> GetByZoneAsync(int zoneId, CancellationToken cancellationToken = default) =>
        await context.ZoneSettings
            .AsNoTracking()
            .Where(s => s.ZoneId == zoneId)
            .Select(s => new ZoneSettingDto(s.SettingId, s.ZoneId, s.HighConsumptionThreshold, s.LowConsumptionThreshold, s.AbnormalReadingFrequency, s.InactiveMeterDuration, s.EmailNotifications, s.Smsnotifications))
            .FirstOrDefaultAsync(cancellationToken);
}
