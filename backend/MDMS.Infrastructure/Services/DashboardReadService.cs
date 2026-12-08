using System.Globalization;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Provides database-backed read aggregations for the Enterprise, Zone Admin, and End-user dashboards.
/// </summary>
public sealed class DashboardReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IDashboardReadService
{
    private const string ConsumptionUnit = "kWh";
    private const string DefaultCurrency = "INR";
    private const int RecentCriticalAlertLimit = 5;

    private static readonly TimeSpan IstOffset = TimeSpan.FromHours(5.5);
    private static readonly TimeZoneInfo IstTimeZone = ResolveIstTimeZone();

    public async Task<EnterpriseDashboardDto> GetEnterpriseDashboardAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        var currency = await GetCurrencyAsync(cancellationToken);

        var zones = await context.Zones
            .AsNoTracking()
            .OrderBy(z => z.ZoneId)
            .Select(z => new { z.ZoneId, z.ZoneName, z.Status })
            .ToListAsync(cancellationToken);

        var meterCounts = await context.Meters
            .AsNoTracking()
            .GroupBy(m => new { m.ZoneId, m.Status })
            .Select(g => new { g.Key.ZoneId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var criticalAlertCounts = await context.Alerts
            .AsNoTracking()
            .Where(a => a.Severity == "Critical")
            .GroupBy(a => a.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var recentCriticalAlerts = await context.Alerts
            .AsNoTracking()
            .Where(a => a.Severity == "Critical")
            .OrderByDescending(a => a.CreatedAt)
            .ThenByDescending(a => a.AlertId)
            .Take(RecentCriticalAlertLimit)
            .Select(a => new EnterpriseRecentAlertDto(
                a.AlertId,
                a.ZoneId,
                a.Zone.ZoneName,
                a.MeterId,
                a.Meter != null ? a.Meter.MeterNumber : null,
                a.Title,
                a.Description,
                a.Severity,
                a.Status,
                a.CreatedAt))
            .ToListAsync(cancellationToken);

        var latestReadingUtc = await context.MeterReadings
            .AsNoTracking()
            .MaxAsync(r => (DateTime?)r.ReadingTime, cancellationToken);

        PeriodComparisonWindow? window = latestReadingUtc.HasValue
            ? BuildMonthComparisonWindow(ToIstDate(latestReadingUtc.Value))
            : null;

        Dictionary<int, decimal> currentByZone = [];
        Dictionary<int, decimal> previousByZone = [];

        if (window is not null)
        {
            var rawReadings = await context.MeterReadings
                .AsNoTracking()
                .Where(r => ((r.ReadingTime >= window.CurrentStartUtc && r.ReadingTime < window.CurrentEndUtc)
                        || (r.ReadingTime >= window.PreviousStartUtc && r.ReadingTime < window.PreviousEndUtc))
                    && r.Consumption != null)
                .Select(r => new
                {
                    r.Meter.ZoneId,
                    r.MeterId,
                    r.ReadingTime,
                    Consumption = r.Consumption!.Value,
                    r.Notes
                })
                .ToListAsync(cancellationToken);

            foreach (var zoneGroup in rawReadings.GroupBy(x => x.ZoneId))
            {
                var deduped = ReportingTimeHelper.DeduplicateHourlyAndDailyRollups(
                    zoneGroup.Select(x => new ReportingTimeHelper.ConsumptionSample(
                        x.MeterId,
                        x.ReadingTime,
                        x.Consumption,
                        x.Notes)));

                decimal currSum = 0m;
                decimal prevSum = 0m;
                bool hasCurr = false;
                bool hasPrev = false;

                foreach (var sample in deduped)
                {
                    var sampleUtc = sample.ReadingTime.Kind == DateTimeKind.Utc
                        ? sample.ReadingTime
                        : DateTime.SpecifyKind(sample.ReadingTime, DateTimeKind.Utc);

                    if (sampleUtc >= window.CurrentStartUtc && sampleUtc < window.CurrentEndUtc)
                    {
                        currSum += sample.Consumption;
                        hasCurr = true;
                    }
                    else if (sampleUtc >= window.PreviousStartUtc && sampleUtc < window.PreviousEndUtc)
                    {
                        prevSum += sample.Consumption;
                        hasPrev = true;
                    }
                }

                if (hasCurr)
                {
                    currentByZone[zoneGroup.Key] = currSum;
                }

                if (hasPrev)
                {
                    previousByZone[zoneGroup.Key] = prevSum;
                }
            }
        }

        var zoneAverages = new List<ZoneConsumptionAverageDto>(zones.Count);
        foreach (var zone in zones)
        {
            var zoneMeterGroups = meterCounts.Where(m => m.ZoneId == zone.ZoneId).ToList();
            var zoneMeterCount = zoneMeterGroups.Sum(m => m.Count);
            var zoneActiveCount = zoneMeterGroups.Where(m => m.Status == "Active").Sum(m => m.Count);

            var hasZoneData = currentByZone.TryGetValue(zone.ZoneId, out var rawCurrent);
            var totalCurrent = Round2(rawCurrent);
            var avgCurrent = zoneMeterCount > 0 ? Round2(rawCurrent / zoneMeterCount) : 0m;

            decimal? avgPrevious = null;
            if (zoneMeterCount > 0 && previousByZone.TryGetValue(zone.ZoneId, out var rawPrevious))
            {
                avgPrevious = Round2(rawPrevious / zoneMeterCount);
            }

            var changePercent = CalculateDeltaPercent(avgCurrent, avgPrevious);

            zoneAverages.Add(new ZoneConsumptionAverageDto(
                zone.ZoneId,
                zone.ZoneName,
                zone.Status,
                zoneMeterCount,
                zoneActiveCount,
                totalCurrent,
                avgCurrent,
                avgPrevious,
                changePercent,
                hasZoneData));
        }

        var activeZones = zones.Count(z => z.Status == "Active");
        var totalMeters = meterCounts.Sum(m => m.Count);
        var activeMeters = meterCounts.Where(m => m.Status == "Active").Sum(m => m.Count);
        var deactivatedMeters = meterCounts.Where(m => m.Status == "Deactivated").Sum(m => m.Count);
        var pendingMeters = meterCounts.Where(m => m.Status == "Pending").Sum(m => m.Count);

        var openCritical = criticalAlertCounts.Where(a => a.Status == "Open").Sum(a => a.Count);
        var ackCritical = criticalAlertCounts.Where(a => a.Status == "Acknowledged").Sum(a => a.Count);
        var resolvedCritical = criticalAlertCounts.Where(a => a.Status == "Resolved").Sum(a => a.Count);

        var networkAvg = zoneAverages.Count > 0
            ? Round2(zoneAverages.Average(z => z.AverageConsumptionPerMeterKwh))
            : 0m;

        return new EnterpriseDashboardDto(
            TotalZones: zones.Count,
            ActiveZones: activeZones,
            DeactivatedZones: zones.Count - activeZones,
            TotalMeters: totalMeters,
            ActiveMeters: activeMeters,
            DeactivatedMeters: deactivatedMeters,
            PendingMeters: pendingMeters,
            TotalCriticalAlerts: openCritical + ackCritical + resolvedCritical,
            OpenCriticalAlerts: openCritical,
            AcknowledgedCriticalAlerts: ackCritical,
            ResolvedCriticalAlerts: resolvedCritical,
            PendingCriticalAlerts: openCritical + ackCritical,
            NetworkAveragePerMeterKwh: networkAvg,
            HasConsumptionData: window is not null && currentByZone.Count > 0,
            AsOfDate: window?.LatestDate,
            CurrentPeriodLabel: window?.CurrentLabel,
            ComparisonPeriodLabel: window is not null && previousByZone.Count > 0 ? window.PreviousLabel : null,
            Unit: ConsumptionUnit,
            Currency: currency,
            ZoneConsumptionAverages: zoneAverages,
            RecentCriticalAlerts: recentCriticalAlerts,
            LastSyncedAtUtc: latestReadingUtc.HasValue ? DateTime.SpecifyKind(latestReadingUtc.Value, DateTimeKind.Utc) : null);
    }

    public async Task<EnterpriseMapSummaryDto> GetEnterpriseMapSummaryAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        var zones = await context.Zones
            .AsNoTracking()
            .OrderBy(z => z.ZoneId)
            .Select(z => new
            {
                z.ZoneId,
                z.ZoneName,
                z.Location,
                z.Status,
                z.Latitude,
                z.Longitude
            })
            .ToListAsync(cancellationToken);

        var userCountsByZone = await context.Users
            .AsNoTracking()
            .Where(u => u.ZoneId != null)
            .GroupBy(u => u.ZoneId!.Value)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ZoneId, x => x.Count, cancellationToken);

        var customerCountsByZone = await context.Users
            .AsNoTracking()
            .Where(u => u.ZoneId != null && context.UserRoles.Any(ur =>
                ur.UserId == u.Id &&
                context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)))
            .GroupBy(u => u.ZoneId!.Value)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ZoneId, x => x.Count, cancellationToken);

        var meterCounts = await context.Meters
            .AsNoTracking()
            .GroupBy(m => new { m.ZoneId, m.Status })
            .Select(g => new { g.Key.ZoneId, g.Key.Status, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var criticalAlertCounts = await context.Alerts
            .AsNoTracking()
            .Where(a => a.Severity == "Critical" && a.Status != "Resolved")
            .GroupBy(a => a.ZoneId)
            .Select(g => new { ZoneId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.ZoneId, x => x.Count, cancellationToken);

        var latestReadingUtc = await context.MeterReadings
            .AsNoTracking()
            .MaxAsync(r => (DateTime?)r.ReadingTime, cancellationToken);

        PeriodComparisonWindow? window = latestReadingUtc.HasValue
            ? BuildMonthComparisonWindow(ToIstDate(latestReadingUtc.Value))
            : null;

        Dictionary<int, decimal> currentByZone = [];
        if (window is not null)
        {
            var rawMonthReadings = await context.MeterReadings
                .AsNoTracking()
                .Where(r => r.ReadingTime >= window.CurrentStartUtc
                    && r.ReadingTime < window.CurrentEndUtc
                    && r.Consumption != null)
                .Select(r => new
                {
                    r.Meter.ZoneId,
                    Sample = new ReportingTimeHelper.ConsumptionSample(
                        r.MeterId,
                        r.ReadingTime,
                        r.Consumption!.Value,
                        r.Notes)
                })
                .ToListAsync(cancellationToken);

            foreach (var zoneGroup in rawMonthReadings.GroupBy(x => x.ZoneId))
            {
                var deduped = ReportingTimeHelper.DeduplicateHourlyAndDailyRollups(zoneGroup.Select(x => x.Sample));
                currentByZone[zoneGroup.Key] = deduped.Sum(s => s.Consumption);
            }
        }

        var items = new List<EnterpriseZoneMapItemDto>(zones.Count);
        foreach (var zone in zones)
        {
            var zoneMeters = meterCounts.Where(m => m.ZoneId == zone.ZoneId).ToList();
            var meterCount = zoneMeters.Sum(m => m.Count);
            var activeMeterCount = zoneMeters.Where(m => m.Status == "Active").Sum(m => m.Count);
            var hasConsumption = currentByZone.TryGetValue(zone.ZoneId, out var rawKwh);

            items.Add(new EnterpriseZoneMapItemDto(
                ZoneId: zone.ZoneId,
                ZoneName: zone.ZoneName,
                Location: zone.Location,
                Status: zone.Status,
                Latitude: zone.Latitude,
                Longitude: zone.Longitude,
                UserCount: userCountsByZone.GetValueOrDefault(zone.ZoneId),
                CustomerCount: customerCountsByZone.GetValueOrDefault(zone.ZoneId),
                MeterCount: meterCount,
                ActiveMeterCount: activeMeterCount,
                CurrentMonthConsumptionKwh: Round2(rawKwh),
                CriticalAlertCount: criticalAlertCounts.GetValueOrDefault(zone.ZoneId),
                HasConsumptionData: hasConsumption));
        }

        return new EnterpriseMapSummaryDto(
            AsOfDate: window?.LatestDate,
            CurrentPeriodLabel: window?.CurrentLabel,
            Unit: ConsumptionUnit,
            Zones: items);
    }

    public async Task<ZoneDashboardDto?> GetZoneDashboardAsync(int zoneId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (currentUser is { IsConsumer: true })
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, zoneId);
        }

        var zone = await context.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == zoneId)
            .Select(z => new { z.ZoneId, z.ZoneName, z.Location, z.Status })
            .FirstOrDefaultAsync(cancellationToken);

        if (zone is null)
        {
            return null;
        }

        var currency = await GetCurrencyAsync(cancellationToken);

        var meterCounts = await context.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == zoneId)
            .GroupBy(m => m.Status)
            .Select(g => new { Status = g.Key, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var alertCounts = await context.Alerts
            .AsNoTracking()
            .Where(a => a.ZoneId == zoneId)
            .GroupBy(a => new { a.Status, a.Severity })
            .Select(g => new { g.Key.Status, g.Key.Severity, Count = g.Count() })
            .ToListAsync(cancellationToken);

        var latestReadingUtc = await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.Meter.ZoneId == zoneId)
            .MaxAsync(r => (DateTime?)r.ReadingTime, cancellationToken);

        var totalMeters = meterCounts.Sum(m => m.Count);
        var activeMeters = meterCounts.Where(m => m.Status == "Active").Sum(m => m.Count);
        var deactivatedMeters = meterCounts.Where(m => m.Status == "Deactivated").Sum(m => m.Count);
        var pendingMeters = meterCounts.Where(m => m.Status == "Pending").Sum(m => m.Count);

        var openAlerts = alertCounts.Where(a => a.Status == "Open").Sum(a => a.Count);
        var ackAlerts = alertCounts.Where(a => a.Status == "Acknowledged").Sum(a => a.Count);
        var resolvedAlerts = alertCounts.Where(a => a.Status == "Resolved").Sum(a => a.Count);
        var criticalPending = alertCounts
            .Where(a => a.Severity == "Critical" && a.Status != "Resolved")
            .Sum(a => a.Count);

        if (!latestReadingUtc.HasValue)
        {
            return new ZoneDashboardDto(
                ZoneId: zone.ZoneId,
                ZoneName: zone.ZoneName,
                Location: zone.Location,
                Status: zone.Status,
                TotalMeters: totalMeters,
                ActiveMeters: activeMeters,
                DeactivatedMeters: deactivatedMeters,
                PendingMeters: pendingMeters,
                PendingAlerts: openAlerts + ackAlerts,
                OpenAlerts: openAlerts,
                AcknowledgedAlerts: ackAlerts,
                ResolvedAlerts: resolvedAlerts,
                CriticalPendingAlerts: criticalPending,
                CurrentTotalKwh: 0m,
                CurrentAvgPerMeterKwh: 0m,
                PreviousAvgPerMeterKwh: null,
                UsageDeltaPercent: null,
                HasConsumptionData: false,
                IsCurrentMonthPartial: false,
                LatestReadingAt: null,
                LatestReadingDate: null,
                CurrentPeriodLabel: null,
                ComparisonPeriodLabel: null,
                Unit: ConsumptionUnit,
                Currency: currency,
                WeeklyConsumptionSeries: [],
                MonthlyConsumptionSeries: []);
        }

        var latestIstDate = ToIstDate(latestReadingUtc.Value);
        var window = BuildMonthComparisonWindow(latestIstDate);
        var weekWindowStart = latestIstDate.AddDays(-13);
        var queryStartUtc = window.PreviousStartUtc < IstDayStartUtc(weekWindowStart)
            ? window.PreviousStartUtc
            : IstDayStartUtc(weekWindowStart);

        // Fetch only bounded ReadingTime + Consumption pairs for this zone across the comparison window.
        var rawReadings = await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.Meter.ZoneId == zoneId
                && r.ReadingTime >= queryStartUtc
                && r.ReadingTime < window.CurrentEndUtc
                && r.Consumption != null)
            .Select(r => new ReportingTimeHelper.ConsumptionSample(r.MeterId, r.ReadingTime, r.Consumption!.Value, r.Notes))
            .ToListAsync(cancellationToken);

        var readings = ReportingTimeHelper.DeduplicateHourlyAndDailyRollups(rawReadings);

        var dailyTotals = new Dictionary<DateOnly, (decimal Total, int Count)>();
        foreach (var reading in readings)
        {
            var istDate = ToIstDate(reading.ReadingTime);
            var existing = dailyTotals.GetValueOrDefault(istDate);
            dailyTotals[istDate] = (existing.Total + reading.Consumption, existing.Count + 1);
        }

        var rawCurrentTotal = SumDailyTotals(dailyTotals, window.CurrentStartDate, window.LatestDate, out var hasCurrentData);
        var rawPrevTotal = SumDailyTotals(dailyTotals, window.PreviousStartDate, window.PreviousEndDate, out var hasPrevData);

        var currentTotalKwh = Round2(rawCurrentTotal);
        var currentAvg = totalMeters > 0 ? Round2(rawCurrentTotal / totalMeters) : 0m;
        decimal? prevAvg = totalMeters > 0 && hasPrevData ? Round2(rawPrevTotal / totalMeters) : null;
        var usageDelta = CalculateDeltaPercent(currentAvg, prevAvg);

        var weeklySeries = BuildDailySeries(dailyTotals, latestIstDate.AddDays(-6), latestIstDate, dayOffsetForPrevious: -7);
        var monthlySeries = BuildMonthDailySeries(dailyTotals, window.CurrentStartDate, window.LatestDate, window.PreviousStartDate);

        return new ZoneDashboardDto(
            ZoneId: zone.ZoneId,
            ZoneName: zone.ZoneName,
            Location: zone.Location,
            Status: zone.Status,
            TotalMeters: totalMeters,
            ActiveMeters: activeMeters,
            DeactivatedMeters: deactivatedMeters,
            PendingMeters: pendingMeters,
            PendingAlerts: openAlerts + ackAlerts,
            OpenAlerts: openAlerts,
            AcknowledgedAlerts: ackAlerts,
            ResolvedAlerts: resolvedAlerts,
            CriticalPendingAlerts: criticalPending,
            CurrentTotalKwh: currentTotalKwh,
            CurrentAvgPerMeterKwh: currentAvg,
            PreviousAvgPerMeterKwh: prevAvg,
            UsageDeltaPercent: usageDelta,
            HasConsumptionData: hasCurrentData,
            IsCurrentMonthPartial: window.IsPartial,
            LatestReadingAt: DateTime.SpecifyKind(latestReadingUtc.Value, DateTimeKind.Utc),
            LatestReadingDate: latestIstDate,
            CurrentPeriodLabel: window.CurrentLabel,
            ComparisonPeriodLabel: hasPrevData ? window.PreviousLabel : null,
            Unit: ConsumptionUnit,
            Currency: currency,
            WeeklyConsumptionSeries: weeklySeries,
            MonthlyConsumptionSeries: monthlySeries);
    }

    public async Task<EndUserDashboardDto?> GetEndUserDashboardAsync(int userId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsConsumer)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, userId);

        var user = await context.Users
            .AsNoTracking()
            .Where(u => u.Id == userId)
            .Select(u => new
            {
                UserId = u.Id,
                u.FullName,
                Role = context.UserRoles
                    .Where(ur => ur.UserId == u.Id)
                    .Join(context.Roles, ur => ur.RoleId, r => r.Id, (ur, r) => r.Name)
                    .FirstOrDefault(),
                u.ZoneId,
                ZoneName = u.Zone != null ? u.Zone.ZoneName : null
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (user is null || !string.Equals(user.Role, MdmsRoles.Consumer, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var currency = await GetCurrencyAsync(cancellationToken);

        var meterSummaries = await context.Meters
            .AsNoTracking()
            .Where(m => m.OwnerUserId == userId)
            .OrderBy(m => m.MeterId)
            .Select(m => new
            {
                m.MeterId,
                m.MeterNumber,
                m.Status,
                m.TariffCategory,
                m.LastReading,
                LatestReading = m.MeterReadings
                    .OrderByDescending(r => r.ReadingTime)
                    .ThenByDescending(r => r.ReadingId)
                    .Select(r => new { r.ReadingTime, r.Source })
                    .FirstOrDefault()
            })
            .ToListAsync(cancellationToken);

        var primaryMeter = meterSummaries
            .OrderByDescending(m => m.LatestReading?.ReadingTime ?? DateTime.MinValue)
            .ThenByDescending(m => m.Status == "Active")
            .ThenBy(m => m.MeterId)
            .FirstOrDefault();

        DateTime? lastSyncedAt = primaryMeter?.LatestReading is not null
            ? DateTime.SpecifyKind(primaryMeter.LatestReading.ReadingTime, DateTimeKind.Utc)
            : null;

        DateOnly? latestReadingDate = lastSyncedAt.HasValue ? ToIstDate(lastSyncedAt.Value) : null;
        decimal currentMonthConsumption = 0m;
        decimal latestDayConsumption = 0m;
        bool hasConsumptionData = false;

        if (latestReadingDate.HasValue)
        {
            var monthStart = new DateOnly(latestReadingDate.Value.Year, latestReadingDate.Value.Month, 1);
            var monthStartUtc = IstDayStartUtc(monthStart);
            var dayStartUtc = IstDayStartUtc(latestReadingDate.Value);
            var periodEndUtc = IstDayStartUtc(latestReadingDate.Value.AddDays(1));

            var rawUserReadings = await context.MeterReadings
                .AsNoTracking()
                .Where(r => r.Meter.OwnerUserId == userId
                    && r.ReadingTime >= monthStartUtc
                    && r.ReadingTime < periodEndUtc
                    && r.Consumption != null)
                .Select(r => new ReportingTimeHelper.ConsumptionSample(r.MeterId, r.ReadingTime, r.Consumption!.Value, r.Notes))
                .ToListAsync(cancellationToken);

            var dedupedUserReadings = ReportingTimeHelper.DeduplicateHourlyAndDailyRollups(rawUserReadings);
            if (dedupedUserReadings.Count > 0)
            {
                decimal monthTotal = 0m;
                decimal latestDayTotal = 0m;
                foreach (var sample in dedupedUserReadings)
                {
                    var sampleUtc = sample.ReadingTime.Kind == DateTimeKind.Utc
                        ? sample.ReadingTime
                        : DateTime.SpecifyKind(sample.ReadingTime, DateTimeKind.Utc);
                    monthTotal += sample.Consumption;
                    if (sampleUtc >= dayStartUtc)
                    {
                        latestDayTotal += sample.Consumption;
                    }
                }

                currentMonthConsumption = Round2(monthTotal);
                latestDayConsumption = Round2(latestDayTotal);
                hasConsumptionData = true;
            }
        }

        var latestBill = await context.Bills
            .AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BillingMonth)
            .ThenByDescending(b => b.BillId)
            .Select(b => new { b.BillId, b.BillingMonth, b.TotalAmount, b.DueDate, b.Status })
            .FirstOrDefaultAsync(cancellationToken);

        var outstandingAgg = await context.Bills
            .AsNoTracking()
            .Where(b => b.UserId == userId && b.Status != "Paid")
            .GroupBy(_ => 1)
            .Select(g => new { Total = g.Sum(b => b.TotalAmount), Count = g.Count() })
            .FirstOrDefaultAsync(cancellationToken);

        var lastPayment = await context.Bills
            .AsNoTracking()
            .Where(b => b.UserId == userId && b.Status == "Paid" && b.PaidOn != null)
            .OrderByDescending(b => b.PaidOn)
            .ThenByDescending(b => b.BillId)
            .Select(b => new { b.TotalAmount, b.PaidOn })
            .FirstOrDefaultAsync(cancellationToken);

        var metersDto = meterSummaries
            .Select(m => new EndUserDashboardMeterDto(
                m.MeterId,
                m.MeterNumber,
                m.Status,
                m.TariffCategory,
                m.LastReading,
                m.LatestReading is not null ? DateTime.SpecifyKind(m.LatestReading.ReadingTime, DateTimeKind.Utc) : null,
                m.LatestReading?.Source))
            .ToList();

        return new EndUserDashboardDto(
            UserId: user.UserId,
            CustomerName: user.FullName,
            ZoneId: user.ZoneId,
            ZoneName: user.ZoneName,
            MeterCount: meterSummaries.Count,
            ActiveMeterCount: meterSummaries.Count(m => m.Status == "Active"),
            SourceMeterId: primaryMeter?.MeterId,
            SourceMeterNumber: primaryMeter?.MeterNumber,
            LastSyncedAt: lastSyncedAt,
            LastReadingSource: primaryMeter?.LatestReading?.Source,
            LatestReadingDate: latestReadingDate,
            CurrentConsumptionKwh: currentMonthConsumption,
            LatestDayConsumptionKwh: latestDayConsumption,
            HasConsumptionData: hasConsumptionData,
            CurrentBillId: latestBill?.BillId,
            CurrentBillingMonth: latestBill?.BillingMonth,
            CurrentBillAmount: latestBill is not null ? Round2(latestBill.TotalAmount) : null,
            CurrentBillDueDate: latestBill?.DueDate,
            CurrentBillStatus: latestBill?.Status,
            OutstandingBalance: Round2(outstandingAgg?.Total ?? 0m),
            UnpaidBillCount: outstandingAgg?.Count ?? 0,
            LastPaymentAmount: lastPayment is not null ? Round2(lastPayment.TotalAmount) : null,
            LastPaidOn: lastPayment?.PaidOn,
            Unit: ConsumptionUnit,
            Currency: currency,
            Meters: metersDto);
    }

    private async Task<string> GetCurrencyAsync(CancellationToken cancellationToken)
    {
        var currency = await context.EnterpriseSettings
            .AsNoTracking()
            .OrderBy(e => e.SettingId)
            .Select(e => e.Currency)
            .FirstOrDefaultAsync(cancellationToken);

        return string.IsNullOrWhiteSpace(currency) ? DefaultCurrency : currency.Trim();
    }

    private static TimeZoneInfo ResolveIstTimeZone()
    {
        foreach (var id in new[] { "Asia/Kolkata", "India Standard Time" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("IST", IstOffset, "India Standard Time", "India Standard Time");
    }

    private static DateOnly ToIstDate(DateTime utcTime)
    {
        var normalizedUtc = utcTime.Kind == DateTimeKind.Utc
            ? utcTime
            : DateTime.SpecifyKind(utcTime, DateTimeKind.Utc);
        var istTime = TimeZoneInfo.ConvertTimeFromUtc(normalizedUtc, IstTimeZone);
        return DateOnly.FromDateTime(istTime);
    }

    private static DateTime IstDayStartUtc(DateOnly date) =>
        new DateTimeOffset(date.Year, date.Month, date.Day, 0, 0, 0, IstOffset).UtcDateTime;

    private static decimal Round2(decimal value) => Math.Round(value, 2, MidpointRounding.AwayFromZero);

    private static decimal? CalculateDeltaPercent(decimal current, decimal? previous)
    {
        if (!previous.HasValue || previous.Value <= 0m)
        {
            return null;
        }

        return Math.Round(((current - previous.Value) / previous.Value) * 100m, 1, MidpointRounding.AwayFromZero);
    }

    private static PeriodComparisonWindow BuildMonthComparisonWindow(DateOnly latestDate)
    {
        var currentStart = new DateOnly(latestDate.Year, latestDate.Month, 1);
        var daysInCurrentMonth = DateTime.DaysInMonth(latestDate.Year, latestDate.Month);
        var isPartial = latestDate.Day < daysInCurrentMonth;

        var prevStart = currentStart.AddMonths(-1);
        var daysInPrevMonth = DateTime.DaysInMonth(prevStart.Year, prevStart.Month);
        var prevEnd = new DateOnly(prevStart.Year, prevStart.Month, Math.Min(latestDate.Day, daysInPrevMonth));

        var currentLabel = isPartial
            ? FormatDaySpanLabel(currentStart, latestDate)
            : currentStart.ToString("MMM yyyy", CultureInfo.InvariantCulture);

        var previousLabel = isPartial
            ? FormatDaySpanLabel(prevStart, prevEnd)
            : prevStart.ToString("MMM yyyy", CultureInfo.InvariantCulture);

        return new PeriodComparisonWindow(
            LatestDate: latestDate,
            CurrentStartDate: currentStart,
            PreviousStartDate: prevStart,
            PreviousEndDate: prevEnd,
            CurrentStartUtc: IstDayStartUtc(currentStart),
            CurrentEndUtc: IstDayStartUtc(latestDate.AddDays(1)),
            PreviousStartUtc: IstDayStartUtc(prevStart),
            PreviousEndUtc: IstDayStartUtc(prevEnd.AddDays(1)),
            IsPartial: isPartial,
            CurrentLabel: currentLabel,
            PreviousLabel: previousLabel);
    }

    private static string FormatDaySpanLabel(DateOnly start, DateOnly end) =>
        $"{start.ToString("MMM d", CultureInfo.InvariantCulture)} – {end.ToString("MMM d", CultureInfo.InvariantCulture)}, {end.Year}";

    private static decimal SumDailyTotals(
        Dictionary<DateOnly, (decimal Total, int Count)> dailyTotals,
        DateOnly start,
        DateOnly end,
        out bool hasData)
    {
        decimal total = 0m;
        hasData = false;

        for (var date = start; date <= end; date = date.AddDays(1))
        {
            if (dailyTotals.TryGetValue(date, out var entry))
            {
                total += entry.Total;
                hasData = true;
            }
        }

        return total;
    }

    private static List<ZoneDashboardChartPointDto> BuildDailySeries(
        Dictionary<DateOnly, (decimal Total, int Count)> dailyTotals,
        DateOnly start,
        DateOnly end,
        int dayOffsetForPrevious)
    {
        var points = new List<ZoneDashboardChartPointDto>();
        for (var date = start; date <= end; date = date.AddDays(1))
        {
            var hasData = dailyTotals.TryGetValue(date, out var current);
            dailyTotals.TryGetValue(date.AddDays(dayOffsetForPrevious), out var previous);

            points.Add(new ZoneDashboardChartPointDto(
                Label: date.ToString("MMM d", CultureInfo.InvariantCulture),
                Date: date,
                CurrentKwh: Round2(current.Total),
                PreviousKwh: Round2(previous.Total),
                HasData: hasData));
        }

        return points;
    }

    private static List<ZoneDashboardChartPointDto> BuildMonthDailySeries(
        Dictionary<DateOnly, (decimal Total, int Count)> dailyTotals,
        DateOnly currentMonthStart,
        DateOnly latestDate,
        DateOnly prevMonthStart)
    {
        var daysInPrevMonth = DateTime.DaysInMonth(prevMonthStart.Year, prevMonthStart.Month);
        var points = new List<ZoneDashboardChartPointDto>(latestDate.Day);

        for (var day = 1; day <= latestDate.Day; day++)
        {
            var currentDate = new DateOnly(currentMonthStart.Year, currentMonthStart.Month, day);
            var hasData = dailyTotals.TryGetValue(currentDate, out var current);

            decimal previousTotal = 0m;
            if (day <= daysInPrevMonth)
            {
                var prevDate = new DateOnly(prevMonthStart.Year, prevMonthStart.Month, day);
                if (dailyTotals.TryGetValue(prevDate, out var previous))
                {
                    previousTotal = previous.Total;
                }
            }

            points.Add(new ZoneDashboardChartPointDto(
                Label: currentDate.ToString("MMM d", CultureInfo.InvariantCulture),
                Date: currentDate,
                CurrentKwh: Round2(current.Total),
                PreviousKwh: Round2(previousTotal),
                HasData: hasData));
        }

        return points;
    }

    private sealed record PeriodComparisonWindow(
        DateOnly LatestDate,
        DateOnly CurrentStartDate,
        DateOnly PreviousStartDate,
        DateOnly PreviousEndDate,
        DateTime CurrentStartUtc,
        DateTime CurrentEndUtc,
        DateTime PreviousStartUtc,
        DateTime PreviousEndUtc,
        bool IsPartial,
        string CurrentLabel,
        string PreviousLabel);
}
