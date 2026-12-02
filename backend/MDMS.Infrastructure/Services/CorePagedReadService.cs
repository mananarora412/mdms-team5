using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using System.Linq.Expressions;

namespace MDMS.Infrastructure.Services;

public sealed class CorePagedReadService(MdmsDbContext db) : ICorePagedReadService
{
    private static string? Search(CorePagedQuery q) => q.NormalizedSearch;
    private static bool Between(DateOnly value, CorePagedQuery q) => (!q.From.HasValue || value >= q.From) && (!q.To.HasValue || value <= q.To);
    private static bool ValidRange(CorePagedQuery q) => !q.From.HasValue || !q.To.HasValue || q.From.Value <= q.To.Value;
    private static DateTime ToUtcIstBoundary(DateOnly date) => DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue).AddHours(-5).AddMinutes(-30), DateTimeKind.Utc);
    private static void ValidateFilter(string? value, string field, params string[] allowed)
    {
        if (!string.IsNullOrWhiteSpace(value) && !allowed.Contains(value.Trim(), StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException($"Unsupported {field} value '{value}'.");
    }

    public async Task<PagedResult<ZoneListItemDto>> GetZonesAsync(CorePagedQuery q, CancellationToken ct)
    {
        ValidateFilter(q.Status, "status", "Active", "Deactivated");
        if (!ValidRange(q)) throw new ArgumentException("From must be on or before To.");
        var term = Search(q);
        var source = db.Zones.AsNoTracking().Where(z => (q.Status == null || EF.Functions.ILike(z.Status, q.Status.Trim())) &&
            (term == null || EF.Functions.ILike(z.ZoneName, $"%{term}%") || EF.Functions.ILike(z.Location ?? "", $"%{term}%") || EF.Functions.ILike(z.Pincode ?? "", $"%{term}%")));
        var rows = source.Select(z => new ZoneListItemDto(z.ZoneId, z.ZoneName, z.Location, z.Pincode, z.Status, z.AdminUserId,
            z.AdminUser == null ? null : z.AdminUser.FullName, z.Users.Count(u => u.Role == "Consumer"), db.Meters.Count(m => m.ZoneId == z.ZoneId)));
        var ordered = Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<ZoneListItemDto>, IOrderedQueryable<ZoneListItemDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["zoneName"] = x => x.OrderBy(v => v.ZoneName), ["status"] = x => x.OrderBy(v => v.Status), ["customerCount"] = x => x.OrderBy(v => v.CustomerCount), ["meterCount"] = x => x.OrderBy(v => v.MeterCount) }, x => x.OrderBy(v => v.ZoneId), x => x.ThenBy(v => v.ZoneId));
        return await ordered.ToPagedResultAsync(q, ct);
    }

    public async Task<ZoneListItemDto?> GetZoneDetailsAsync(int id, CancellationToken ct) => await db.Zones.AsNoTracking().Where(z => z.ZoneId == id)
        .Select(z => new ZoneListItemDto(z.ZoneId, z.ZoneName, z.Location, z.Pincode, z.Status, z.AdminUserId,
            z.AdminUser == null ? null : z.AdminUser.FullName, z.Users.Count(u => u.Role == "Consumer"), db.Meters.Count(m => m.ZoneId == z.ZoneId)))
        .FirstOrDefaultAsync(ct);

    public async Task<PagedResult<UserListItemDto>> GetUsersAsync(CorePagedQuery q, CancellationToken ct)
    {
        ValidateFilter(q.Status, "status", "Active", "Deactivated", "Pending");
        ValidateFilter(q.Role, "role", "EnterpriseAdmin", "ZoneAdmin", "Consumer");
        var term = Search(q);
        var source = db.Users.AsNoTracking().Where(u => (!q.ZoneId.HasValue || u.ZoneId == q.ZoneId) &&
            (q.Status == null || EF.Functions.ILike(u.Status, q.Status.Trim())) && (q.Role == null || EF.Functions.ILike(u.Role, q.Role.Trim())) &&
            (term == null || EF.Functions.ILike(u.FullName, $"%{term}%") || EF.Functions.ILike(u.Email, $"%{term}%") || EF.Functions.ILike(u.Phone ?? "", $"%{term}%")));
        var rows = source.Select(u => new UserListItemDto(u.UserId, u.FullName, u.Email, u.Phone, u.Role, u.Status, u.ZoneId,
            u.Zone == null ? null : u.Zone.ZoneName, u.Meters.Count, u.CreatedAt));
        var ordered = Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<UserListItemDto>, IOrderedQueryable<UserListItemDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["fullName"] = x => x.OrderBy(v => v.FullName), ["email"] = x => x.OrderBy(v => v.Email), ["role"] = x => x.OrderBy(v => v.Role), ["status"] = x => x.OrderBy(v => v.Status), ["meterCount"] = x => x.OrderBy(v => v.MeterCount), ["createdAt"] = x => x.OrderBy(v => v.CreatedAt) }, x => x.OrderBy(v => v.FullName), x => x.ThenBy(v => v.UserId));
        return await ordered.ToPagedResultAsync(q, ct);
    }

    public async Task<UserListItemDto?> GetUserDetailsAsync(int id, CancellationToken ct) => await db.Users.AsNoTracking().Where(u => u.UserId == id)
        .Select(u => new UserListItemDto(u.UserId, u.FullName, u.Email, u.Phone, u.Role, u.Status, u.ZoneId,
            u.Zone == null ? null : u.Zone.ZoneName, u.Meters.Count, u.CreatedAt)).FirstOrDefaultAsync(ct);

    public async Task<PagedResult<MeterListItemDto>> GetMetersAsync(CorePagedQuery q, CancellationToken ct)
    {
        ValidateFilter(q.Status, "status", "Active", "Deactivated", "Pending");
        var term = Search(q);
        var source = db.Meters.AsNoTracking().Where(m => (!q.ZoneId.HasValue || m.ZoneId == q.ZoneId) && (!q.UserId.HasValue || m.OwnerUserId == q.UserId) &&
            (q.Status == null || EF.Functions.ILike(m.Status, q.Status.Trim())) && (term == null || EF.Functions.ILike(m.MeterNumber, $"%{term}%") || EF.Functions.ILike(m.User.FullName, $"%{term}%")));
        var rows = source.Select(m => new MeterListItemDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.User.FullName, m.ZoneId,
            db.Zones.Where(z => z.ZoneId == m.ZoneId).Select(z => z.ZoneName).FirstOrDefault()!, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading));
        var ordered = Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<MeterListItemDto>, IOrderedQueryable<MeterListItemDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["meterNumber"] = x => x.OrderBy(v => v.MeterNumber), ["ownerName"] = x => x.OrderBy(v => v.OwnerName), ["zoneName"] = x => x.OrderBy(v => v.ZoneName), ["status"] = x => x.OrderBy(v => v.Status), ["installedDate"] = x => x.OrderBy(v => v.InstalledDate), ["lastReading"] = x => x.OrderBy(v => v.LastReading) }, x => x.OrderBy(v => v.MeterNumber), x => x.ThenBy(v => v.MeterId));
        return await ordered.ToPagedResultAsync(q, ct);
    }

    public async Task<MeterListItemDto?> GetMeterDetailsAsync(int id, CancellationToken ct) => await db.Meters.AsNoTracking().Where(m => m.MeterId == id)
        .Select(m => new MeterListItemDto(m.MeterId, m.MeterNumber, m.OwnerUserId, m.User.FullName, m.ZoneId,
            db.Zones.Where(z => z.ZoneId == m.ZoneId).Select(z => z.ZoneName).FirstOrDefault()!, m.Address, m.Status, m.InstalledDate, m.TariffCategory, m.LastReading))
        .FirstOrDefaultAsync(ct);

    public async Task<PagedResult<BillListItemDto>> GetBillsAsync(CorePagedQuery q, CancellationToken ct)
    {
        ValidateFilter(q.Status, "status", "Paid", "Pending", "Overdue");
        if (!ValidRange(q)) throw new ArgumentException("From must be on or before To.");
        var term = Search(q);
        var source = db.Bills.AsNoTracking().Where(b => (!q.UserId.HasValue || b.UserId == q.UserId) && (q.Status == null || EF.Functions.ILike(b.Status, q.Status.Trim())) &&
            Between(b.BillingMonth, q) && (term == null || EF.Functions.ILike(b.User.FullName, $"%{term}%")));
        var rows = source.Select(b => new BillListItemDto(b.BillId, b.UserId, b.User.FullName, b.User.ZoneId,
            b.User.Zone == null ? null : b.User.Zone.ZoneName, b.BillingMonth, b.TotalAmount, b.DueDate, b.Status, b.PaidOn, b.CreatedAt));
        var ordered = Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<BillListItemDto>, IOrderedQueryable<BillListItemDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["billingMonth"] = x => x.OrderBy(v => v.BillingMonth), ["totalAmount"] = x => x.OrderBy(v => v.TotalAmount), ["dueDate"] = x => x.OrderBy(v => v.DueDate), ["status"] = x => x.OrderBy(v => v.Status), ["customerName"] = x => x.OrderBy(v => v.CustomerName) }, x => x.OrderByDescending(v => v.BillingMonth), x => x.ThenBy(v => v.BillId));
        return await ordered.ToPagedResultAsync(q, ct);
    }

    public async Task<BillDetailDto?> GetBillDetailsAsync(int id, CancellationToken ct) => await db.Bills.AsNoTracking().Where(b => b.BillId == id)
        .Select(b => new BillDetailDto(b.BillId, b.UserId, b.User.FullName, b.User.ZoneId, b.User.Zone == null ? null : b.User.Zone.ZoneName,
            b.BillingMonth, b.TotalAmount, b.DueDate, b.Status, b.PaidOn,
            b.BillDays.OrderBy(d => d.ReadingDate).Select(d => new BillDayDto(d.BillDayId, d.BillId, d.ReadingDate, d.MeterReading, d.Consumption, d.Cost)).ToList()))
        .FirstOrDefaultAsync(ct);

    public async Task<PagedResult<BillDayDto>> GetBillDaysAsync(CorePagedQuery q, CancellationToken ct)
    {
        if (!ValidRange(q)) throw new ArgumentException("From must be on or before To.");
        var source = db.BillDays.AsNoTracking().Where(d => (!q.BillId.HasValue || d.BillId == q.BillId) && Between(d.ReadingDate, q));
        var rows = source.Select(d => new BillDayDto(d.BillDayId, d.BillId, d.ReadingDate, d.MeterReading, d.Consumption, d.Cost));
        return await Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<BillDayDto>, IOrderedQueryable<BillDayDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["readingDate"] = x => x.OrderBy(v => v.ReadingDate), ["consumption"] = x => x.OrderBy(v => v.Consumption), ["cost"] = x => x.OrderBy(v => v.Cost) }, x => x.OrderBy(v => v.ReadingDate), x => x.ThenBy(v => v.BillDayId)).ToPagedResultAsync(q, ct);
    }

    public async Task<PagedResult<MeterReadingDetailDto>> GetReadingsAsync(CorePagedQuery q, CancellationToken ct)
    {
        if (!ValidRange(q)) throw new ArgumentException("From must be on or before To.");
        var from = q.From.HasValue ? ToUtcIstBoundary(q.From.Value) : (DateTime?)null;
        var to = q.To.HasValue ? ToUtcIstBoundary(q.To.Value.AddDays(1)) : (DateTime?)null;
        var source = db.MeterReadings.AsNoTracking().Where(r => (!q.MeterId.HasValue || r.MeterId == q.MeterId) &&
            (!q.UserId.HasValue || r.Meter.OwnerUserId == q.UserId) && (!q.ZoneId.HasValue || r.Meter.ZoneId == q.ZoneId) &&
            (!from.HasValue || r.ReadingTime >= from) && (!to.HasValue || r.ReadingTime < to));
        var term = Search(q);
        if (term != null) source = source.Where(r => EF.Functions.ILike(r.Meter.MeterNumber, $"%{term}%") || EF.Functions.ILike(r.Meter.User.FullName, $"%{term}%"));
        var rows = source.Select(r => new MeterReadingDetailDto(r.ReadingId, r.MeterId, r.Meter.MeterNumber, r.Meter.OwnerUserId,
            r.Meter.User.FullName, r.Meter.ZoneId, r.ReadingTime, r.ReadingValue, r.Consumption, r.Source, r.Notes));
        return await Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<MeterReadingDetailDto>, IOrderedQueryable<MeterReadingDetailDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["readingTime"] = x => x.OrderBy(v => v.ReadingTime), ["readingValue"] = x => x.OrderBy(v => v.ReadingValue), ["consumption"] = x => x.OrderBy(v => v.Consumption), ["meterNumber"] = x => x.OrderBy(v => v.MeterNumber) }, x => x.OrderByDescending(v => v.ReadingTime), x => x.ThenBy(v => v.ReadingId)).ToPagedResultAsync(q, ct);
    }

    public async Task<PagedResult<AlertListItemDto>> GetAlertsAsync(CorePagedQuery q, CancellationToken ct)
    {
        ValidateFilter(q.Status, "status", "Open", "Acknowledged", "Resolved");
        ValidateFilter(q.Severity, "severity", "Critical", "Warning", "Info");
        var term = Search(q);
        var source = db.Alerts.AsNoTracking().Where(a => (!q.ZoneId.HasValue || a.ZoneId == q.ZoneId) && (!q.MeterId.HasValue || a.MeterId == q.MeterId) &&
            (q.Status == null || EF.Functions.ILike(a.Status, q.Status.Trim())) && (q.Severity == null || EF.Functions.ILike(a.Severity, q.Severity.Trim())) &&
            (term == null || EF.Functions.ILike(a.Title, $"%{term}%") || EF.Functions.ILike(a.Description ?? "", $"%{term}%")));
        var rows = source.Select(a => new AlertListItemDto(a.AlertId, a.ZoneId, a.Zone.ZoneName, a.MeterId, a.Meter == null ? null : a.Meter.MeterNumber, a.Title, a.Description, a.Severity, a.Status, a.CreatedAt));
        return await Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<AlertListItemDto>, IOrderedQueryable<AlertListItemDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["createdAt"] = x => x.OrderBy(v => v.CreatedAt), ["severity"] = x => x.OrderBy(v => v.Severity), ["status"] = x => x.OrderBy(v => v.Status), ["zoneName"] = x => x.OrderBy(v => v.ZoneName) }, x => x.OrderByDescending(v => v.CreatedAt), x => x.ThenBy(v => v.AlertId)).ToPagedResultAsync(q, ct);
    }

    public async Task<PagedResult<NotificationDto>> GetNotificationsAsync(CorePagedQuery q, CancellationToken ct)
    {
        ValidateFilter(q.Type, "type", "Billing", "Payment", "HighConsumption", "Maintenance");
        var term = Search(q);
        var source = db.Notifications.AsNoTracking().Where(n => (!q.UserId.HasValue || n.UserId == q.UserId) && (!q.IsRead.HasValue || n.IsRead == q.IsRead) &&
            (q.Type == null || EF.Functions.ILike(n.Type ?? "", q.Type.Trim())) && (term == null || EF.Functions.ILike(n.Title, $"%{term}%") || EF.Functions.ILike(n.Message ?? "", $"%{term}%")));
        var rows = source.Select(n => new NotificationDto(n.NotificationId, n.UserId, n.Title, n.Message, n.Type, n.IsRead, n.CreatedAt));
        return await Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<NotificationDto>, IOrderedQueryable<NotificationDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["createdAt"] = x => x.OrderBy(v => v.CreatedAt), ["title"] = x => x.OrderBy(v => v.Title), ["type"] = x => x.OrderBy(v => v.Type), ["isRead"] = x => x.OrderBy(v => v.IsRead) }, x => x.OrderByDescending(v => v.CreatedAt), x => x.ThenBy(v => v.NotificationId)).ToPagedResultAsync(q, ct);
    }

    public async Task<PagedResult<AuditLogListItemDto>> GetAuditLogsAsync(CorePagedQuery q, CancellationToken ct)
    {
        ValidateFilter(q.Status, "status", "Success", "Failed", "Denied", "Warning");
        if (!ValidRange(q)) throw new ArgumentException("From must be on or before To.");
        var term = Search(q); var from = q.From.HasValue ? ToUtcIstBoundary(q.From.Value) : (DateTime?)null;
        var to = q.To.HasValue ? ToUtcIstBoundary(q.To.Value.AddDays(1)) : (DateTime?)null;
        var source = db.AuditLogs.AsNoTracking().Where(a => (!q.UserId.HasValue || a.UserId == q.UserId) && (!from.HasValue || a.Timestamp >= from) && (!to.HasValue || a.Timestamp < to) &&
            (q.Status == null || EF.Functions.ILike(a.Status ?? "", q.Status.Trim())) && (term == null || EF.Functions.ILike(a.Action, $"%{term}%") || EF.Functions.ILike(a.Resource ?? "", $"%{term}%") || (a.User != null && EF.Functions.ILike(a.User.FullName, $"%{term}%"))));
        var rows = source.Select(a => new AuditLogListItemDto(a.LogId, a.UserId, a.User == null ? null : a.User.FullName, a.Action, a.Resource, a.Status, a.Timestamp));
        return await Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<AuditLogListItemDto>, IOrderedQueryable<AuditLogListItemDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["timestamp"] = x => x.OrderBy(v => v.Timestamp), ["action"] = x => x.OrderBy(v => v.Action), ["status"] = x => x.OrderBy(v => v.Status), ["userName"] = x => x.OrderBy(v => v.UserName) }, x => x.OrderByDescending(v => v.Timestamp), x => x.ThenBy(v => v.LogId)).ToPagedResultAsync(q, ct);
    }

    public async Task<PagedResult<ZoneSettingDto>> GetZoneSettingsAsync(CorePagedQuery q, CancellationToken ct)
    {
        var source = db.ZoneSettings.AsNoTracking().Where(s => !q.ZoneId.HasValue || s.ZoneId == q.ZoneId);
        var rows = source.Select(s => new ZoneSettingDto(s.SettingId, s.ZoneId, s.HighConsumptionThreshold, s.LowConsumptionThreshold, s.AbnormalReadingFrequency, s.InactiveMeterDuration, s.EmailNotifications, s.Smsnotifications));
        return await Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<ZoneSettingDto>, IOrderedQueryable<ZoneSettingDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["zoneId"] = x => x.OrderBy(v => v.ZoneId), ["highConsumptionThreshold"] = x => x.OrderBy(v => v.HighConsumptionThreshold) }, x => x.OrderBy(v => v.ZoneId), x => x.ThenBy(v => v.SettingId)).ToPagedResultAsync(q, ct);
    }

    public async Task<PagedResult<EnterpriseSettingDto>> GetEnterpriseSettingsAsync(CorePagedQuery q, CancellationToken ct)
    {
        var rows = db.EnterpriseSettings.AsNoTracking().Select(s => new EnterpriseSettingDto(s.SettingId, s.DataRetentionPeriod, s.AutoLogoutTimer, s.AuditLogRetention, s.TimeZone, s.DefaultLanguage, s.Currency, s.EmailNotifications, s.Smsnotifications));
        return await Sort(q.SortBy, q.SortDir, rows, new Dictionary<string, Func<IQueryable<EnterpriseSettingDto>, IOrderedQueryable<EnterpriseSettingDto>>>(StringComparer.OrdinalIgnoreCase)
        { ["settingId"] = x => x.OrderBy(v => v.SettingId), ["currency"] = x => x.OrderBy(v => v.Currency), ["timeZone"] = x => x.OrderBy(v => v.TimeZone) }, x => x.OrderBy(v => v.SettingId), x => x.ThenBy(v => v.SettingId)).ToPagedResultAsync(q, ct);
    }

    public async Task<UserNotificationPreferenceDto?> GetNotificationPreferencesAsync(int userId, CancellationToken ct) => await db.UserNotificationPreferences.AsNoTracking()
        .Where(p => p.UserId == userId).Select(p => new UserNotificationPreferenceDto(p.PreferenceId, p.UserId, p.EmailNotifications, p.Smsnotifications, p.UpdatedAt)).FirstOrDefaultAsync(ct);

    private static IOrderedQueryable<T> Sort<T>(string? sortBy, string? sortDir, IQueryable<T> rows,
        IReadOnlyDictionary<string, Func<IQueryable<T>, IOrderedQueryable<T>>> allowed,
        Func<IQueryable<T>, IOrderedQueryable<T>> defaultSort,
        Func<IOrderedQueryable<T>, IOrderedQueryable<T>> tieBreak)
    {
        var descending = string.Equals(sortDir?.Trim(), "desc", StringComparison.OrdinalIgnoreCase);
        if (!string.IsNullOrWhiteSpace(sortBy) && !allowed.TryGetValue(sortBy.Trim(), out _))
            throw new ArgumentException($"Unsupported sortBy value '{sortBy}'.");
        var ordered = string.IsNullOrWhiteSpace(sortBy) ? defaultSort(rows) : allowed[sortBy.Trim()](rows);
        if (descending) ordered = ReversePrimary(ordered);
        return tieBreak(ordered);
    }

    private static IOrderedQueryable<T> ReversePrimary<T>(IOrderedQueryable<T> ordered)
    {
        if (ordered.Expression is not MethodCallExpression call || call.Method.Name is not ("OrderBy" or "OrderByDescending"))
            return ordered;
        var method = call.Method.Name == "OrderBy" ? "OrderByDescending" : "OrderBy";
        var methodInfo = typeof(Queryable).GetMethods().Single(candidate => candidate.Name == method && candidate.IsGenericMethodDefinition &&
            candidate.GetGenericArguments().Length == 2 && candidate.GetParameters().Length == 2)
            .MakeGenericMethod(call.Method.GetGenericArguments());
        var descending = Expression.Call(methodInfo, call.Arguments);
        return (IOrderedQueryable<T>)ordered.Provider.CreateQuery<T>(descending);
    }
}


