using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Provides database-backed Zone Admin usage reports and Enterprise Admin zone comparison reports.
/// </summary>
public sealed class ReportReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IReportReadService
{
    private const string ConsumptionUnit = "kWh";

    public async Task<ZoneUsageReportDto?> GetZoneUsageReportAsync(
        int zoneId,
        DateOnly? from,
        DateOnly? to,
        int? meterId,
        int? userId,
        PagedQuery pagedQuery,
        CancellationToken cancellationToken = default)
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
            .Select(z => new { z.ZoneId, z.ZoneName })
            .FirstOrDefaultAsync(cancellationToken);

        if (zone is null)
        {
            return null;
        }

        if (meterId.HasValue)
        {
            var meterValid = await context.Meters
                .AsNoTracking()
                .AnyAsync(m => m.MeterId == meterId.Value
                    && m.ZoneId == zoneId
                    && (!userId.HasValue || m.OwnerUserId == userId.Value), cancellationToken);
            if (!meterValid)
            {
                return null;
            }
        }

        if (userId.HasValue)
        {
            var userValid = await context.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == userId.Value && u.ZoneId == zoneId &&
                    context.UserRoles.Any(ur =>
                        ur.UserId == u.Id &&
                        context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)),
                    cancellationToken);
            if (!userValid)
            {
                return null;
            }
        }

        DateOnly effectiveFrom;
        DateOnly effectiveTo;

        if (from.HasValue && to.HasValue)
        {
            effectiveFrom = from.Value;
            effectiveTo = to.Value;
        }
        else
        {
            var latestReadingUtc = await context.MeterReadings
                .AsNoTracking()
                .Where(r => r.Meter.ZoneId == zoneId
                    && (!meterId.HasValue || r.MeterId == meterId.Value)
                    && (!userId.HasValue || r.Meter.OwnerUserId == userId.Value))
                .MaxAsync(r => (DateTime?)r.ReadingTime, cancellationToken);

            var anchorDate = latestReadingUtc.HasValue
                ? ReportingTimeHelper.ToIstDate(latestReadingUtc.Value)
                : ReportingTimeHelper.ToIstDate(DateTime.UtcNow);

            effectiveFrom = new DateOnly(anchorDate.Year, anchorDate.Month, 1);
            effectiveTo = anchorDate;
        }

        var spanDays = effectiveTo.DayNumber - effectiveFrom.DayNumber + 1;
        var prevTo = effectiveFrom.AddDays(-1);
        var prevFrom = prevTo.AddDays(-(spanDays - 1));

        var currStartUtc = ReportingTimeHelper.IstDayStartUtc(effectiveFrom);
        var currEndUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(effectiveTo);
        var prevStartUtc = ReportingTimeHelper.IstDayStartUtc(prevFrom);
        var prevEndUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(prevTo);

        var filteredReadings = context.MeterReadings
            .AsNoTracking()
            .Where(r => r.Meter.ZoneId == zoneId
                && (!meterId.HasValue || r.MeterId == meterId.Value)
                && (!userId.HasValue || r.Meter.OwnerUserId == userId.Value));

        var trendSamples = await filteredReadings
            .Where(r => r.Consumption != null
                && ((r.ReadingTime >= currStartUtc && r.ReadingTime < currEndUtc)
                    || (r.ReadingTime >= prevStartUtc && r.ReadingTime < prevEndUtc)))
            .Select(r => new { r.ReadingTime, Consumption = r.Consumption!.Value })
            .ToListAsync(cancellationToken);

        var dailyTotals = new Dictionary<DateOnly, (decimal Total, int Count)>();
        foreach (var sample in trendSamples)
        {
            var date = ReportingTimeHelper.ToIstDate(sample.ReadingTime);
            var entry = dailyTotals.GetValueOrDefault(date);
            dailyTotals[date] = (entry.Total + sample.Consumption, entry.Count + 1);
        }

        var trendSeries = new List<ChartPointDto>(spanDays);
        decimal totalConsumption = 0m;
        int totalReadingCount = 0;

        for (var i = 0; i < spanDays; i++)
        {
            var currDate = effectiveFrom.AddDays(i);
            var prevDate = prevFrom.AddDays(i);

            var hasCurr = dailyTotals.TryGetValue(currDate, out var currEntry);
            dailyTotals.TryGetValue(prevDate, out var prevEntry);

            totalConsumption += currEntry.Total;
            totalReadingCount += currEntry.Count;

            trendSeries.Add(new ChartPointDto(
                Label: ReportingTimeHelper.FormatMonthDay(currDate),
                PeriodStart: currDate,
                PeriodEnd: currDate,
                CurrentKwh: ReportingTimeHelper.Round2(currEntry.Total),
                PreviousKwh: ReportingTimeHelper.Round2(prevEntry.Total),
                HasData: hasCurr));
        }

        var metersBaseQuery = context.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == zoneId
                && (!meterId.HasValue || m.MeterId == meterId.Value)
                && (!userId.HasValue || m.OwnerUserId == userId.Value));

        var meterCount = await metersBaseQuery.CountAsync(cancellationToken);
        var activeMeterCount = await metersBaseQuery.CountAsync(m => m.Status == "Active", cancellationToken);

        var search = pagedQuery.NormalizedSearch;
        if (!string.IsNullOrEmpty(search))
        {
            var pattern = $"%{search}%";
            metersBaseQuery = metersBaseQuery.Where(m =>
                EF.Functions.ILike(m.MeterNumber, pattern) ||
                EF.Functions.ILike(m.User.FullName, pattern));
        }

        var projectedRows = metersBaseQuery.Select(m => new MeterReportProjection
        {
            MeterId = m.MeterId,
            MeterNumber = m.MeterNumber,
            OwnerUserId = m.OwnerUserId,
            OwnerName = m.User.FullName,
            Status = m.Status,
            TariffCategory = m.TariffCategory,
            TotalConsumptionKwh = m.MeterReadings
                .Where(r => r.ReadingTime >= currStartUtc && r.ReadingTime < currEndUtc && r.Consumption != null)
                .Sum(r => (decimal?)r.Consumption) ?? 0m,
            ReadingCount = m.MeterReadings
                .Count(r => r.ReadingTime >= currStartUtc && r.ReadingTime < currEndUtc),
            LastReadingAt = m.MeterReadings
                .Where(r => r.ReadingTime >= currStartUtc && r.ReadingTime < currEndUtc)
                .Max(r => (DateTime?)r.ReadingTime),
            LastReading = m.LastReading
        });

        var orderedRows = ApplyMeterSort(projectedRows, pagedQuery.SortBy, pagedQuery.SortDir)
            .Select(m => new ZoneUsageReportRowDto(
                m.MeterId,
                m.MeterNumber,
                m.OwnerUserId,
                m.OwnerName,
                m.Status,
                m.TariffCategory,
                m.TotalConsumptionKwh,
                m.TotalConsumptionKwh / spanDays,
                m.ReadingCount,
                m.LastReadingAt,
                m.LastReading));

        var pagedMetersRaw = await orderedRows.ToPagedResultAsync(pagedQuery, cancellationToken);
        var roundedItems = pagedMetersRaw.Items
            .Select(r => r with
            {
                TotalConsumptionKwh = ReportingTimeHelper.Round2(r.TotalConsumptionKwh),
                AverageDailyKwh = ReportingTimeHelper.Round2(r.AverageDailyKwh)
            })
            .ToList();
        var pagedMeters = PagedResult<ZoneUsageReportRowDto>.Create(
            roundedItems,
            pagedMetersRaw.Page,
            pagedMetersRaw.PageSize,
            pagedMetersRaw.TotalCount);

        var roundedTotal = ReportingTimeHelper.Round2(totalConsumption);
        var avgDaily = spanDays > 0 ? ReportingTimeHelper.Round2(totalConsumption / spanDays) : 0m;

        return new ZoneUsageReportDto(
            ZoneId: zone.ZoneId,
            ZoneName: zone.ZoneName,
            From: effectiveFrom,
            To: effectiveTo,
            MeterId: meterId,
            UserId: userId,
            Unit: ConsumptionUnit,
            TotalConsumptionKwh: roundedTotal,
            AverageDailyConsumptionKwh: avgDaily,
            MeterCount: meterCount,
            ActiveMeterCount: activeMeterCount,
            ReadingCount: totalReadingCount,
            HasData: totalReadingCount > 0,
            TrendSeries: trendSeries,
            MeterSummaries: pagedMeters);
    }

    public async Task<ZoneComparisonReportDto> GetZoneComparisonReportAsync(
        string timeRange,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
        var normalizedRange = string.IsNullOrWhiteSpace(timeRange)
            ? "Month"
            : timeRange.Trim().ToLowerInvariant() switch
            {
                "week" => "Week",
                "month" => "Month",
                "year" => "Year",
                _ => "Month"
            };

        var latestReadingUtc = await context.MeterReadings
            .AsNoTracking()
            .MaxAsync(r => (DateTime?)r.ReadingTime, cancellationToken);

        var anchorDate = latestReadingUtc.HasValue
            ? ReportingTimeHelper.ToIstDate(latestReadingUtc.Value)
            : ReportingTimeHelper.ToIstDate(DateTime.UtcNow);

        DateOnly currentFrom;
        DateOnly currentTo;
        DateOnly prevFrom;
        DateOnly prevTo;

        if (from.HasValue && to.HasValue)
        {
            currentFrom = from.Value;
            currentTo = to.Value;
            var spanDays = currentTo.DayNumber - currentFrom.DayNumber + 1;
            prevTo = currentFrom.AddDays(-1);
            prevFrom = prevTo.AddDays(-(spanDays - 1));
        }
        else if (normalizedRange == "Week")
        {
            currentFrom = anchorDate.AddDays(-6);
            currentTo = anchorDate;
            prevFrom = anchorDate.AddDays(-13);
            prevTo = anchorDate.AddDays(-7);
        }
        else if (normalizedRange == "Year")
        {
            currentFrom = new DateOnly(anchorDate.Year, anchorDate.Month, 1).AddMonths(-11);
            currentTo = anchorDate;
            prevFrom = currentFrom.AddMonths(-12);
            prevTo = currentFrom.AddDays(-1);
        }
        else
        {
            currentFrom = new DateOnly(anchorDate.Year, anchorDate.Month, 1);
            currentTo = anchorDate;
            prevFrom = currentFrom.AddMonths(-1);
            var prevDay = Math.Min(anchorDate.Day, DateTime.DaysInMonth(prevFrom.Year, prevFrom.Month));
            prevTo = new DateOnly(prevFrom.Year, prevFrom.Month, prevDay);
        }

        var currStartUtc = ReportingTimeHelper.IstDayStartUtc(currentFrom);
        var currEndUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(currentTo);
        var prevStartUtc = ReportingTimeHelper.IstDayStartUtc(prevFrom);
        var prevEndUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(prevTo);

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

        var currentByZone = await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.ReadingTime >= currStartUtc && r.ReadingTime < currEndUtc && r.Consumption != null)
            .GroupBy(r => r.Meter.ZoneId)
            .Select(g => new { ZoneId = g.Key, TotalKwh = g.Sum(r => r.Consumption!.Value) })
            .ToDictionaryAsync(x => x.ZoneId, x => x.TotalKwh, cancellationToken);

        var previousByZone = await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.ReadingTime >= prevStartUtc && r.ReadingTime < prevEndUtc && r.Consumption != null)
            .GroupBy(r => r.Meter.ZoneId)
            .Select(g => new { ZoneId = g.Key, TotalKwh = g.Sum(r => r.Consumption!.Value) })
            .ToDictionaryAsync(x => x.ZoneId, x => x.TotalKwh, cancellationToken);

        var items = new List<ZoneComparisonItemDto>(zones.Count);
        decimal totalCurrent = 0m;
        decimal totalPrevious = 0m;

        foreach (var zone in zones)
        {
            var zoneMeters = meterCounts.Where(m => m.ZoneId == zone.ZoneId).ToList();
            var meterCount = zoneMeters.Sum(m => m.Count);
            var activeCount = zoneMeters.Where(m => m.Status == "Active").Sum(m => m.Count);

            var hasData = currentByZone.TryGetValue(zone.ZoneId, out var rawCurr);
            previousByZone.TryGetValue(zone.ZoneId, out var rawPrev);

            totalCurrent += rawCurr;
            totalPrevious += rawPrev;

            var avgCurr = meterCount > 0 ? ReportingTimeHelper.Round2(rawCurr / meterCount) : 0m;
            decimal? avgPrev = meterCount > 0 && previousByZone.ContainsKey(zone.ZoneId)
                ? ReportingTimeHelper.Round2(rawPrev / meterCount)
                : null;

            items.Add(new ZoneComparisonItemDto(
                ZoneId: zone.ZoneId,
                ZoneName: zone.ZoneName,
                Status: zone.Status,
                MeterCount: meterCount,
                ActiveMeterCount: activeCount,
                CurrentTotalKwh: ReportingTimeHelper.Round2(rawCurr),
                PreviousTotalKwh: ReportingTimeHelper.Round2(rawPrev),
                CurrentAvgPerMeterKwh: avgCurr,
                PreviousAvgPerMeterKwh: avgPrev,
                ChangePercent: avgPrev.HasValue ? ReportingTimeHelper.CalculateDeltaPercent(avgCurr, avgPrev.Value) : null,
                HasData: hasData));
        }

        var networkAvg = items.Count > 0
            ? ReportingTimeHelper.Round2(items.Average(z => z.CurrentAvgPerMeterKwh))
            : 0m;

        return new ZoneComparisonReportDto(
            TimeRange: normalizedRange,
            From: currentFrom,
            To: currentTo,
            PreviousFrom: prevFrom,
            PreviousTo: prevTo,
            Unit: ConsumptionUnit,
            TotalCurrentKwh: ReportingTimeHelper.Round2(totalCurrent),
            TotalPreviousKwh: ReportingTimeHelper.Round2(totalPrevious),
            NetworkAveragePerMeterKwh: networkAvg,
            HasData: currentByZone.Count > 0,
            Zones: items);
    }

    private static IQueryable<MeterReportProjection> ApplyMeterSort(
        IQueryable<MeterReportProjection> query,
        string? sortBy,
        string? sortDir)
    {
        var desc = string.Equals(sortDir?.Trim(), "desc", StringComparison.OrdinalIgnoreCase);
        var key = sortBy?.Trim().ToLowerInvariant();

        return (key, desc) switch
        {
            ("ownername", false) => query.OrderBy(m => m.OwnerName).ThenBy(m => m.MeterId),
            ("ownername", true) => query.OrderByDescending(m => m.OwnerName).ThenBy(m => m.MeterId),
            ("status", false) => query.OrderBy(m => m.Status).ThenBy(m => m.MeterId),
            ("status", true) => query.OrderByDescending(m => m.Status).ThenBy(m => m.MeterId),
            ("tariffcategory", false) => query.OrderBy(m => m.TariffCategory).ThenBy(m => m.MeterId),
            ("tariffcategory", true) => query.OrderByDescending(m => m.TariffCategory).ThenBy(m => m.MeterId),
            ("totalconsumptionkwh" or "averagedailykwh", false) => query.OrderBy(m => m.TotalConsumptionKwh).ThenBy(m => m.MeterId),
            ("totalconsumptionkwh" or "averagedailykwh", true) => query.OrderByDescending(m => m.TotalConsumptionKwh).ThenBy(m => m.MeterId),
            ("readingcount", false) => query.OrderBy(m => m.ReadingCount).ThenBy(m => m.MeterId),
            ("readingcount", true) => query.OrderByDescending(m => m.ReadingCount).ThenBy(m => m.MeterId),
            ("lastreadingat", false) => query.OrderBy(m => m.LastReadingAt).ThenBy(m => m.MeterId),
            ("lastreadingat", true) => query.OrderByDescending(m => m.LastReadingAt).ThenBy(m => m.MeterId),
            (_, true) => query.OrderByDescending(m => m.MeterNumber).ThenBy(m => m.MeterId),
            _ => query.OrderBy(m => m.MeterNumber).ThenBy(m => m.MeterId)
        };
    }

    private sealed class MeterReportProjection
    {
        public int MeterId { get; init; }
        public string MeterNumber { get; init; } = null!;
        public int OwnerUserId { get; init; }
        public string OwnerName { get; init; } = null!;
        public string Status { get; init; } = null!;
        public string? TariffCategory { get; init; }
        public decimal TotalConsumptionKwh { get; init; }
        public int ReadingCount { get; init; }
        public DateTime? LastReadingAt { get; init; }
        public decimal? LastReading { get; init; }
    }
}
