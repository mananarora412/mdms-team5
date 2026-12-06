using System.Globalization;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Provides database-backed consumption trend analytics and historical user-status summaries.
/// </summary>
public sealed class AnalyticsReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IAnalyticsReadService
{
    private const string ConsumptionUnit = "kWh";

    public async Task<ChartSeriesDto?> GetConsumptionAnalyticsAsync(
        string scope,
        int? scopeId,
        int? meterId,
        string timeRange,
        string? granularity,
        DateOnly? from,
        DateOnly? to,
        CancellationToken cancellationToken = default)
    {
        var normalizedScope = scope.Trim().ToLowerInvariant();
        if (normalizedScope == "end-user")
        {
            normalizedScope = "user";
        }
        var normalizedRange = NormalizeTimeRange(timeRange);

        var scopedQuery = await BuildScopedReadingsQueryAsync(
            normalizedScope,
            scopeId,
            meterId,
            cancellationToken);

        if (scopedQuery is null)
        {
            return null;
        }

        var effectiveGranularity = ResolveGranularity(normalizedScope, meterId, normalizedRange, granularity);

        var latestReadingUtc = await scopedQuery
            .MaxAsync(r => (DateTime?)r.ReadingTime, cancellationToken);

        var anchorDate = latestReadingUtc.HasValue
            ? ReportingTimeHelper.ToIstDate(latestReadingUtc.Value)
            : ReportingTimeHelper.ToIstDate(DateTime.UtcNow);

        var (currentFrom, currentTo, prevFrom, prevTo) = ResolvePeriods(
            normalizedRange,
            anchorDate,
            from,
            to);

        var prevStartUtc = ReportingTimeHelper.IstDayStartUtc(prevFrom);
        var currentEndUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(currentTo);
        var currentStartUtc = ReportingTimeHelper.IstDayStartUtc(currentFrom);
        var prevEndUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(prevTo);

        var rawReadings = await scopedQuery
            .Where(r => r.Consumption != null
                && ((r.ReadingTime >= currentStartUtc && r.ReadingTime < currentEndUtc)
                    || (r.ReadingTime >= prevStartUtc && r.ReadingTime < prevEndUtc)))
            .Select(r => new ReportingTimeHelper.ConsumptionSample(r.MeterId, r.ReadingTime, r.Consumption!.Value, r.Notes))
            .ToListAsync(cancellationToken);

        var readings = ReportingTimeHelper.DeduplicateHourlyAndDailyRollups(rawReadings);

        var points = effectiveGranularity switch
        {
            "hourly" => BuildHourlyPoints(readings, currentFrom, currentTo, prevFrom, prevTo),
            "weekly" => BuildWeeklyPoints(readings, currentFrom, currentTo, prevFrom, prevTo),
            "monthly" => BuildMonthlyPoints(readings, currentFrom, currentTo, prevFrom, prevTo),
            _ => BuildDailyPoints(readings, currentFrom, currentTo, prevFrom, prevTo)
        };

        var totalCurrent = ReportingTimeHelper.Round2(points.Sum(p => p.CurrentKwh));
        var totalPrevious = ReportingTimeHelper.Round2(points.Sum(p => p.PreviousKwh));
        var avgPerBucket = points.Count > 0
            ? ReportingTimeHelper.Round2(totalCurrent / points.Count)
            : 0m;
        var hasData = points.Any(p => p.HasData);
        var peak = hasData
            ? points.Where(p => p.HasData).OrderByDescending(p => p.CurrentKwh).FirstOrDefault()
            : null;

        return new ChartSeriesDto(
            Scope: normalizedScope,
            ScopeId: normalizedScope == "enterprise" ? null : scopeId,
            MeterId: meterId,
            TimeRange: normalizedRange,
            Granularity: effectiveGranularity,
            From: currentFrom,
            To: currentTo,
            PreviousFrom: prevFrom,
            PreviousTo: prevTo,
            Unit: ConsumptionUnit,
            TotalCurrentKwh: totalCurrent,
            TotalPreviousKwh: totalPrevious,
            AveragePerBucketKwh: avgPerBucket,
            ChangePercent: totalPrevious > 0m ? ReportingTimeHelper.CalculateDeltaPercent(totalCurrent, totalPrevious) : null,
            PeakLabel: peak?.Label,
            PeakKwh: peak?.CurrentKwh,
            HasData: hasData,
            Points: points);
    }

    public async Task<UserStatusAnalyticsDto> GetUserStatusAnalyticsAsync(
        int year,
        string? role,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }
        var normalizedRole = NormalizeRoleFilter(role);
        var yearStartUtc = ReportingTimeHelper.IstDayStartUtc(new DateOnly(year, 1, 1));
        var yearEndUtc = ReportingTimeHelper.IstDayStartUtc(new DateOnly(year + 1, 1, 1));

        var baseHistoryQuery = context.UserStatusHistories.AsNoTracking();
        if (normalizedRole is not null)
        {
            baseHistoryQuery = baseHistoryQuery.Where(h =>
                context.UserRoles.Any(ur =>
                    ur.UserId == h.UserId &&
                    context.Roles.Any(r => r.Id == ur.RoleId && r.Name == normalizedRole)));
        }

        var minEffectiveFrom = await baseHistoryQuery
            .MinAsync(h => (DateTime?)h.EffectiveFrom, cancellationToken);

        var maxEffectiveFrom = await baseHistoryQuery
            .MaxAsync(h => (DateTime?)h.EffectiveFrom, cancellationToken);

        var availableYears = new List<int>();
        if (minEffectiveFrom.HasValue && maxEffectiveFrom.HasValue)
        {
            var startYear = ReportingTimeHelper.ToIstDate(minEffectiveFrom.Value).Year;
            var endYear = Math.Max(
                ReportingTimeHelper.ToIstDate(maxEffectiveFrom.Value).Year,
                ReportingTimeHelper.ToIstDate(DateTime.UtcNow).Year);

            for (var y = startYear; y <= endYear; y++)
            {
                availableYears.Add(y);
            }
        }

        var overlappingRecords = await baseHistoryQuery
            .Where(h => h.EffectiveFrom < yearEndUtc && (h.EffectiveTo == null || h.EffectiveTo > yearStartUtc))
            .Select(h => new { h.UserId, h.Status, h.EffectiveFrom, h.HistoryId })
            .ToListAsync(cancellationToken);

        var latestByUser = overlappingRecords
            .GroupBy(h => h.UserId)
            .Select(g => g
                .OrderByDescending(h => h.EffectiveFrom)
                .ThenByDescending(h => h.HistoryId)
                .First().Status)
            .ToList();

        var totalUsers = latestByUser.Count;
        var activeUsers = latestByUser.Count(s => s == "Active");
        var deactivatedUsers = latestByUser.Count(s => s == "Deactivated");
        var pendingUsers = latestByUser.Count(s => s == "Pending");

        var breakdown = new List<UserStatusCountDto>
        {
            BuildStatusCount("Active", activeUsers, totalUsers),
            BuildStatusCount("Deactivated", deactivatedUsers, totalUsers),
            BuildStatusCount("Pending", pendingUsers, totalUsers)
        };

        return new UserStatusAnalyticsDto(
            Year: year,
            RoleFilter: normalizedRole,
            TotalUsers: totalUsers,
            ActiveUsers: activeUsers,
            DeactivatedUsers: deactivatedUsers,
            PendingUsers: pendingUsers,
            HasData: totalUsers > 0,
            AvailableYears: availableYears,
            Breakdown: breakdown);
    }

    public async Task<MeterLifecycleAnalyticsDto?> GetMeterLifecycleAnalyticsAsync(
        int? year,
        int? zoneId,
        CancellationToken cancellationToken = default)
    {
        var targetYear = year ?? ReportingTimeHelper.ToIstDate(DateTime.UtcNow).Year;
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (currentUser.IsConsumer)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        int? effectiveZoneId = zoneId;
        if (currentUser.IsZoneAdmin)
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, zoneId);
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return null;
            }
        }

        var metersQuery = context.Meters.AsNoTracking();
        if (effectiveZoneId.HasValue)
        {
            metersQuery = metersQuery.Where(m => m.ZoneId == effectiveZoneId.Value);
        }

        var meters = await metersQuery
            .Select(m => new
            {
                m.MeterId,
                m.Status,
                m.InstalledDate,
                OwnerCreatedAt = m.User.CreatedAt
            })
            .ToListAsync(cancellationToken);

        var meterIds = meters.Select(m => m.MeterId).ToHashSet();
        var meterResources = meters.Select(m => $"Meter:{m.MeterId}").ToList();

        var lifecycleEventsByMeter = new Dictionary<int, List<(string Action, DateTime Timestamp, long LogId, string? Details)>>();
        if (meterResources.Count > 0)
        {
            var auditEvents = await context.AuditLogs
                .AsNoTracking()
                .Where(a => a.Status == "Success"
                    && a.Timestamp != null
                    && a.Resource != null
                    && meterResources.Contains(a.Resource)
                    && (a.Action == "Meter.Create" || a.Action == "Meter.Activate" || a.Action == "Meter.Deactivate"))
                .OrderBy(a => a.Timestamp)
                .ThenBy(a => a.LogId)
                .Select(a => new { a.Resource, a.Action, Timestamp = a.Timestamp!.Value, a.LogId, a.Details })
                .ToListAsync(cancellationToken);

            foreach (var ev in auditEvents)
            {
                if (ev.Resource is not null && ev.Resource.StartsWith("Meter:", StringComparison.Ordinal)
                    && int.TryParse(ev.Resource.AsSpan("Meter:".Length), out var parsedMeterId)
                    && meterIds.Contains(parsedMeterId))
                {
                    if (!lifecycleEventsByMeter.TryGetValue(parsedMeterId, out var list))
                    {
                        list = [];
                        lifecycleEventsByMeter[parsedMeterId] = list;
                    }

                    list.Add((ev.Action, ev.Timestamp, ev.LogId, ev.Details));
                }
            }
        }

        var currentIstYear = ReportingTimeHelper.ToIstDate(DateTime.UtcNow).Year;
        var candidateYears = new List<int>();
        foreach (var m in meters)
        {
            if (m.InstalledDate.HasValue)
            {
                candidateYears.Add(m.InstalledDate.Value.Year);
            }
            else if (m.OwnerCreatedAt.HasValue)
            {
                candidateYears.Add(ReportingTimeHelper.ToIstDate(m.OwnerCreatedAt.Value).Year);
            }
        }
        foreach (var evList in lifecycleEventsByMeter.Values)
        {
            foreach (var ev in evList)
            {
                candidateYears.Add(ReportingTimeHelper.ToIstDate(ev.Timestamp).Year);
            }
        }

        var availableYears = new List<int>();
        if (candidateYears.Count > 0)
        {
            var minYear = candidateYears.Min();
            var maxYear = Math.Max(candidateYears.Max(), currentIstYear);
            for (var y = minYear; y <= maxYear; y++)
            {
                availableYears.Add(y);
            }
        }

        var yearEndDate = new DateOnly(targetYear, 12, 31);
        var yearEndUtc = ReportingTimeHelper.IstDayStartUtc(new DateOnly(targetYear + 1, 1, 1));

        int activeCount = 0;
        int deactivatedCount = 0;
        int pendingCount = 0;

        foreach (var m in meters)
        {
            lifecycleEventsByMeter.TryGetValue(m.MeterId, out var events);

            var createdDate = m.InstalledDate
                ?? (m.OwnerCreatedAt.HasValue ? ReportingTimeHelper.ToIstDate(m.OwnerCreatedAt.Value) : (DateOnly?)null);

            if (createdDate.HasValue && createdDate.Value > yearEndDate)
            {
                continue;
            }

            string resolvedStatus;
            if (events is { Count: > 0 })
            {
                var upToYearEnd = events.Where(e => e.Timestamp < yearEndUtc).ToList();
                var afterYearEnd = events.Where(e => e.Timestamp >= yearEndUtc).ToList();

                if (upToYearEnd.Count > 0)
                {
                    var lastInOrBeforeYear = upToYearEnd[^1];
                    resolvedStatus = lastInOrBeforeYear.Action switch
                    {
                        "Meter.Activate" => "Active",
                        "Meter.Deactivate" => "Deactivated",
                        "Meter.Create" => InferStatusFromPostYearEvents(afterYearEnd, m.Status),
                        _ => m.Status
                    };
                }
                else
                {
                    // No events in or before the target year, but events exist after it.
                    var firstAfter = afterYearEnd[0];
                    if (firstAfter.Action == "Meter.Create" && !m.InstalledDate.HasValue)
                    {
                        // Created after target year
                        continue;
                    }

                    resolvedStatus = InferStatusFromPostYearEvents(afterYearEnd, m.Status);
                }
            }
            else
            {
                resolvedStatus = m.Status;
            }

            switch (resolvedStatus)
            {
                case "Active":
                    activeCount++;
                    break;
                case "Deactivated":
                    deactivatedCount++;
                    break;
                case "Pending":
                    pendingCount++;
                    break;
            }
        }

        var totalMeters = activeCount + deactivatedCount + pendingCount;
        var breakdown = new List<MeterStatusCountDto>
        {
            BuildMeterStatusCount("Active", activeCount, totalMeters),
            BuildMeterStatusCount("Deactivated", deactivatedCount, totalMeters),
            BuildMeterStatusCount("Pending", pendingCount, totalMeters)
        };

        const string semanticsNote =
            "Year-end snapshot (Dec 31, IST) of meters installed on or before Dec 31 of the selected year. " +
            "Lifecycle transitions are reconstructed from persisted Meter.InstalledDate and successful AuditLogs " +
            "(Meter.Create, Meter.Activate, Meter.Deactivate); schema limitation: Meters lacks a dedicated " +
            "MeterStatusHistories table, so meters with no recorded lifecycle audit events fall back to current Meter.Status.";

        return new MeterLifecycleAnalyticsDto(
            Year: targetYear,
            ZoneId: effectiveZoneId,
            TotalMeters: totalMeters,
            ActiveMeters: activeCount,
            DeactivatedMeters: deactivatedCount,
            PendingMeters: pendingCount,
            HasData: totalMeters > 0,
            AvailableYears: availableYears,
            Breakdown: breakdown,
            SemanticsNote: semanticsNote);
    }

    private async Task<IQueryable<MeterReading>?> BuildScopedReadingsQueryAsync(
        string scope,
        int? scopeId,
        int? meterId,
        CancellationToken cancellationToken)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.MeterReadings.AsNoTracking();

        switch (scope)
        {
            case "user":
                int? requiredUserZoneId = null;
                if (currentUser is { IsConsumer: true })
                {
                    AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, scopeId);
                }
                else if (currentUser is { IsZoneAdmin: true })
                {
                    requiredUserZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
                }

                var consumerExists = await context.Users
                    .AsNoTracking()
                    .AnyAsync(u => u.Id == scopeId!.Value &&
                        (!requiredUserZoneId.HasValue || u.ZoneId == requiredUserZoneId.Value) &&
                        context.UserRoles.Any(ur =>
                            ur.UserId == u.Id &&
                            context.Roles.Any(r => r.Id == ur.RoleId && r.Name == MdmsRoles.Consumer)),
                        cancellationToken);
                if (!consumerExists)
                {
                    return null;
                }

                if (meterId.HasValue)
                {
                    var ownedMeterExists = await context.Meters
                        .AsNoTracking()
                        .AnyAsync(m => m.MeterId == meterId.Value && m.OwnerUserId == scopeId!.Value, cancellationToken);
                    if (!ownedMeterExists)
                    {
                        return null;
                    }

                    return query.Where(r => r.MeterId == meterId.Value);
                }

                return query.Where(r => r.Meter.OwnerUserId == scopeId!.Value);

            case "zone":
                if (currentUser is { IsConsumer: true })
                {
                    throw new MDMS.Application.Exceptions.ForbiddenAccessException();
                }
                else if (currentUser is { IsZoneAdmin: true })
                {
                    AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, scopeId);
                }

                var zoneExists = await context.Zones
                    .AsNoTracking()
                    .AnyAsync(z => z.ZoneId == scopeId!.Value, cancellationToken);
                if (!zoneExists)
                {
                    return null;
                }

                if (meterId.HasValue)
                {
                    var zoneMeterExists = await context.Meters
                        .AsNoTracking()
                        .AnyAsync(m => m.MeterId == meterId.Value && m.ZoneId == scopeId!.Value, cancellationToken);
                    if (!zoneMeterExists)
                    {
                        return null;
                    }

                    return query.Where(r => r.MeterId == meterId.Value);
                }

                return query.Where(r => r.Meter.ZoneId == scopeId!.Value);

            case "meter":
                var targetMeterId = meterId ?? scopeId!.Value;
                var meterQuery = context.Meters
                    .AsNoTracking()
                    .Where(m => m.MeterId == targetMeterId);

                if (currentUser is { IsZoneAdmin: true })
                {
                    var authorizedZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
                    meterQuery = meterQuery.Where(m => m.ZoneId == authorizedZoneId);
                }
                else if (currentUser is { IsConsumer: true })
                {
                    meterQuery = meterQuery.Where(m => m.OwnerUserId == currentUser.UserId);
                }

                var meterExists = await meterQuery.AnyAsync(cancellationToken);
                if (!meterExists)
                {
                    return null;
                }

                return query.Where(r => r.MeterId == targetMeterId);

            case "enterprise":
                if (!currentUser.IsEnterpriseAdmin)
                {
                    throw new MDMS.Application.Exceptions.ForbiddenAccessException();
                }
                if (meterId.HasValue)
                {
                    var anyMeterExists = await context.Meters
                        .AsNoTracking()
                        .AnyAsync(m => m.MeterId == meterId.Value, cancellationToken);
                    if (!anyMeterExists)
                    {
                        return null;
                    }

                    return query.Where(r => r.MeterId == meterId.Value);
                }

                return query;

            default:
                return null;
        }
    }

    private static string NormalizeTimeRange(string timeRange) =>
        timeRange.Trim().ToLowerInvariant() switch
        {
            "day" => "Day",
            "week" => "Week",
            "month" => "Month",
            "year" => "Year",
            _ => "Week"
        };

    private static string ResolveGranularity(
        string scope,
        int? meterId,
        string timeRange,
        string? requestedGranularity)
    {
        if (!string.IsNullOrWhiteSpace(requestedGranularity))
        {
            return requestedGranularity.Trim().ToLowerInvariant();
        }

        return timeRange switch
        {
            "Day" => "hourly",
            "Week" => "daily",
            "Month" => "weekly",
            "Year" => "monthly",
            _ => "daily"
        };
    }

    private static (DateOnly CurrentFrom, DateOnly CurrentTo, DateOnly PrevFrom, DateOnly PrevTo) ResolvePeriods(
        string timeRange,
        DateOnly anchorDate,
        DateOnly? from,
        DateOnly? to)
    {
        if (from.HasValue && to.HasValue)
        {
            var spanDays = to.Value.DayNumber - from.Value.DayNumber + 1;
            var prevTo = from.Value.AddDays(-1);
            var prevFrom = prevTo.AddDays(-(spanDays - 1));
            return (from.Value, to.Value, prevFrom, prevTo);
        }

        return timeRange switch
        {
            "Day" => (anchorDate, anchorDate, anchorDate.AddDays(-1), anchorDate.AddDays(-1)),
            "Week" => (anchorDate.AddDays(-6), anchorDate, anchorDate.AddDays(-13), anchorDate.AddDays(-7)),
            "Month" => BuildMonthPeriods(anchorDate),
            "Year" => BuildYearPeriods(anchorDate),
            _ => (anchorDate.AddDays(-6), anchorDate, anchorDate.AddDays(-13), anchorDate.AddDays(-7))
        };
    }

    private static (DateOnly, DateOnly, DateOnly, DateOnly) BuildMonthPeriods(DateOnly anchorDate)
    {
        var currentFrom = new DateOnly(anchorDate.Year, anchorDate.Month, 1);
        var prevFrom = currentFrom.AddMonths(-1);
        var prevDay = Math.Min(anchorDate.Day, DateTime.DaysInMonth(prevFrom.Year, prevFrom.Month));
        var prevTo = new DateOnly(prevFrom.Year, prevFrom.Month, prevDay);
        return (currentFrom, anchorDate, prevFrom, prevTo);
    }

    private static (DateOnly, DateOnly, DateOnly, DateOnly) BuildYearPeriods(DateOnly anchorDate)
    {
        var currentFrom = new DateOnly(anchorDate.Year, anchorDate.Month, 1).AddMonths(-11);
        var prevFrom = currentFrom.AddMonths(-12);
        var prevTo = currentFrom.AddDays(-1);
        return (currentFrom, anchorDate, prevFrom, prevTo);
    }

    private static List<ChartPointDto> BuildHourlyPoints(
        List<ReportingTimeHelper.ConsumptionSample> readings,
        DateOnly currentFrom,
        DateOnly currentTo,
        DateOnly prevFrom,
        DateOnly prevTo)
    {
        var currentByHour = new decimal[24];
        var currentHasData = new bool[24];
        var prevByHour = new decimal[24];

        foreach (var reading in readings)
        {
            var ist = ReportingTimeHelper.ToIstDateTime(reading.ReadingTime);
            var date = DateOnly.FromDateTime(ist);
            var hour = ist.Hour;

            if (date >= currentFrom && date <= currentTo)
            {
                currentByHour[hour] += reading.Consumption;
                currentHasData[hour] = true;
            }
            else if (date >= prevFrom && date <= prevTo)
            {
                prevByHour[hour] += reading.Consumption;
            }
        }

        var points = new List<ChartPointDto>(24);
        for (var hour = 0; hour < 24; hour++)
        {
            points.Add(new ChartPointDto(
                Label: $"{hour:00}:00",
                PeriodStart: currentFrom,
                PeriodEnd: currentTo,
                CurrentKwh: ReportingTimeHelper.Round2(currentByHour[hour]),
                PreviousKwh: ReportingTimeHelper.Round2(prevByHour[hour]),
                HasData: currentHasData[hour]));
        }

        return points;
    }

    private static List<ChartPointDto> BuildDailyPoints(
        List<ReportingTimeHelper.ConsumptionSample> readings,
        DateOnly currentFrom,
        DateOnly currentTo,
        DateOnly prevFrom,
        DateOnly prevTo)
    {
        var dailyTotals = GroupByIstDate(readings);
        var spanDays = currentTo.DayNumber - currentFrom.DayNumber + 1;
        var points = new List<ChartPointDto>(spanDays);

        for (var i = 0; i < spanDays; i++)
        {
            var currDate = currentFrom.AddDays(i);
            var prevDate = prevFrom.AddDays(i);

            var hasData = dailyTotals.TryGetValue(currDate, out var currVal);
            decimal prevVal = 0m;
            if (prevDate <= prevTo && dailyTotals.TryGetValue(prevDate, out var foundPrev))
            {
                prevVal = foundPrev;
            }

            points.Add(new ChartPointDto(
                Label: ReportingTimeHelper.FormatMonthDay(currDate),
                PeriodStart: currDate,
                PeriodEnd: currDate,
                CurrentKwh: ReportingTimeHelper.Round2(currVal),
                PreviousKwh: ReportingTimeHelper.Round2(prevVal),
                HasData: hasData));
        }

        return points;
    }

    private static List<ChartPointDto> BuildWeeklyPoints(
        List<ReportingTimeHelper.ConsumptionSample> readings,
        DateOnly currentFrom,
        DateOnly currentTo,
        DateOnly prevFrom,
        DateOnly prevTo)
    {
        var dailyTotals = GroupByIstDate(readings);
        var totalDays = currentTo.DayNumber - currentFrom.DayNumber + 1;
        var weekCount = (int)Math.Ceiling(totalDays / 7.0);
        var points = new List<ChartPointDto>(weekCount);

        for (var w = 0; w < weekCount; w++)
        {
            var bucketStart = currentFrom.AddDays(w * 7);
            var bucketEnd = bucketStart.AddDays(6);
            if (bucketEnd > currentTo)
            {
                bucketEnd = currentTo;
            }

            var prevBucketStart = prevFrom.AddDays(w * 7);
            var prevBucketEnd = prevBucketStart.AddDays(6);
            if (prevBucketEnd > prevTo)
            {
                prevBucketEnd = prevTo;
            }

            var currSum = SumRange(dailyTotals, bucketStart, bucketEnd, out var hasData);
            var prevSum = prevBucketStart <= prevTo
                ? SumRange(dailyTotals, prevBucketStart, prevBucketEnd, out _)
                : 0m;

            points.Add(new ChartPointDto(
                Label: $"Week {w + 1}",
                PeriodStart: bucketStart,
                PeriodEnd: bucketEnd,
                CurrentKwh: ReportingTimeHelper.Round2(currSum),
                PreviousKwh: ReportingTimeHelper.Round2(prevSum),
                HasData: hasData));
        }

        return points;
    }

    private static List<ChartPointDto> BuildMonthlyPoints(
        List<ReportingTimeHelper.ConsumptionSample> readings,
        DateOnly currentFrom,
        DateOnly currentTo,
        DateOnly prevFrom,
        DateOnly prevTo)
    {
        var monthlyTotals = new Dictionary<(int Year, int Month), decimal>();
        foreach (var reading in readings)
        {
            var istDate = ReportingTimeHelper.ToIstDate(reading.ReadingTime);
            var key = (istDate.Year, istDate.Month);
            monthlyTotals[key] = monthlyTotals.GetValueOrDefault(key) + reading.Consumption;
        }

        var currMonthCursor = new DateOnly(currentFrom.Year, currentFrom.Month, 1);
        var currEndMonth = new DateOnly(currentTo.Year, currentTo.Month, 1);
        var prevMonthCursor = new DateOnly(prevFrom.Year, prevFrom.Month, 1);
        var prevEndMonth = new DateOnly(prevTo.Year, prevTo.Month, 1);

        var points = new List<ChartPointDto>();
        while (currMonthCursor <= currEndMonth)
        {
            var currKey = (currMonthCursor.Year, currMonthCursor.Month);
            var hasData = monthlyTotals.TryGetValue(currKey, out var currVal);

            decimal prevVal = 0m;
            if (prevMonthCursor <= prevEndMonth)
            {
                var prevKey = (prevMonthCursor.Year, prevMonthCursor.Month);
                monthlyTotals.TryGetValue(prevKey, out prevVal);
            }

            var monthEnd = new DateOnly(
                currMonthCursor.Year,
                currMonthCursor.Month,
                DateTime.DaysInMonth(currMonthCursor.Year, currMonthCursor.Month));
            if (monthEnd > currentTo)
            {
                monthEnd = currentTo;
            }

            var monthStart = currMonthCursor < currentFrom ? currentFrom : currMonthCursor;

            points.Add(new ChartPointDto(
                Label: ReportingTimeHelper.FormatMonthYear(currMonthCursor),
                PeriodStart: monthStart,
                PeriodEnd: monthEnd,
                CurrentKwh: ReportingTimeHelper.Round2(currVal),
                PreviousKwh: ReportingTimeHelper.Round2(prevVal),
                HasData: hasData));

            currMonthCursor = currMonthCursor.AddMonths(1);
            prevMonthCursor = prevMonthCursor.AddMonths(1);
        }

        return points;
    }

    private static Dictionary<DateOnly, decimal> GroupByIstDate(List<ReportingTimeHelper.ConsumptionSample> readings)
    {
        var result = new Dictionary<DateOnly, decimal>();
        foreach (var reading in readings)
        {
            var date = ReportingTimeHelper.ToIstDate(reading.ReadingTime);
            result[date] = result.GetValueOrDefault(date) + reading.Consumption;
        }

        return result;
    }

    private static decimal SumRange(
        Dictionary<DateOnly, decimal> dailyTotals,
        DateOnly start,
        DateOnly end,
        out bool hasData)
    {
        decimal total = 0m;
        hasData = false;
        for (var d = start; d <= end; d = d.AddDays(1))
        {
            if (dailyTotals.TryGetValue(d, out var val))
            {
                total += val;
                hasData = true;
            }
        }

        return total;
    }

    private static string? NormalizeRoleFilter(string? role)
    {
        if (string.IsNullOrWhiteSpace(role))
        {
            return null;
        }

        return role.Trim().ToLowerInvariant() switch
        {
            "enterpriseadmin" => "EnterpriseAdmin",
            "zoneadmin" => "ZoneAdmin",
            "consumer" => "Consumer",
            _ => null
        };
    }

    private static UserStatusCountDto BuildStatusCount(string status, int count, int total)
    {
        var pct = total > 0
            ? Math.Round((count * 100m) / total, 1, MidpointRounding.AwayFromZero)
            : 0m;
        return new UserStatusCountDto(status, count, pct);
    }

    private static MeterStatusCountDto BuildMeterStatusCount(string status, int count, int total)
    {
        var pct = total > 0
            ? Math.Round((count * 100m) / total, 1, MidpointRounding.AwayFromZero)
            : 0m;
        return new MeterStatusCountDto(status, count, pct);
    }

    private static string InferStatusFromPostYearEvents(
        List<(string Action, DateTime Timestamp, long LogId, string? Details)> afterYearEnd,
        string fallbackStatus)
    {
        var firstTransition = afterYearEnd.FirstOrDefault(e =>
            e.Action is "Meter.Activate" or "Meter.Deactivate");

        return firstTransition.Action switch
        {
            "Meter.Activate" => "Deactivated",
            "Meter.Deactivate" => "Active",
            _ => fallbackStatus
        };
    }

    public async Task<EnterpriseHeatmapDto> GetEnterpriseConsumptionHeatmapAsync(
        string period,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        var isYear = string.Equals(period?.Trim(), "Year", StringComparison.OrdinalIgnoreCase);
        var normalizedPeriod = isYear ? "Year" : "Month";

        var latestReadingUtc = await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.Consumption != null)
            .MaxAsync(r => (DateTime?)r.ReadingTime, cancellationToken);

        var todayIst = latestReadingUtc.HasValue
            ? ReportingTimeHelper.ToIstDate(latestReadingUtc.Value)
            : ReportingTimeHelper.ToIstDate(DateTime.UtcNow);
        var periodStartDate = isYear
            ? new DateOnly(todayIst.Year, 1, 1)
            : new DateOnly(todayIst.Year, todayIst.Month, 1);
        var startUtc = ReportingTimeHelper.IstDayStartUtc(periodStartDate);
        var endUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(todayIst);

        var zones = await context.Zones
            .AsNoTracking()
            .OrderBy(z => z.ZoneName)
            .ThenBy(z => z.ZoneId)
            .Select(z => new { z.ZoneId, z.ZoneName, z.Status })
            .ToListAsync(cancellationToken);

        var rawReadings = await context.MeterReadings
            .AsNoTracking()
            .Where(r => r.ReadingTime >= startUtc && r.ReadingTime < endUtc && r.Consumption != null)
            .Select(r => new
            {
                r.Meter.ZoneId,
                r.MeterId,
                r.ReadingTime,
                Consumption = r.Consumption!.Value,
                r.Notes
            })
            .ToListAsync(cancellationToken);

        var zoneBucketTotals = new Dictionary<(int ZoneId, string ColumnKey), decimal>();
        foreach (var zoneGroup in rawReadings.GroupBy(r => r.ZoneId))
        {
            var deduped = ReportingTimeHelper.DeduplicateHourlyAndDailyRollups(
                zoneGroup.Select(r => new ReportingTimeHelper.ConsumptionSample(
                    r.MeterId,
                    r.ReadingTime,
                    r.Consumption,
                    r.Notes)));

            foreach (var sample in deduped)
            {
                var istDate = ReportingTimeHelper.ToIstDate(sample.ReadingTime);
                var colKey = isYear
                    ? istDate.Month.ToString("00", CultureInfo.InvariantCulture)
                    : istDate.Day.ToString("00", CultureInfo.InvariantCulture);

                var key = (zoneGroup.Key, colKey);
                zoneBucketTotals[key] = zoneBucketTotals.TryGetValue(key, out var existing)
                    ? existing + sample.Consumption
                    : sample.Consumption;
            }
        }

        var columns = new List<EnterpriseHeatmapColumnDto>();
        if (isYear)
        {
            for (var month = 1; month <= 12; month++)
            {
                var firstOfMonth = new DateOnly(todayIst.Year, month, 1);
                var key = month.ToString("00", CultureInfo.InvariantCulture);
                columns.Add(new EnterpriseHeatmapColumnDto(
                    Key: key,
                    Label: firstOfMonth.ToString("MMM", CultureInfo.InvariantCulture),
                    FullLabel: firstOfMonth.ToString("MMMM yyyy", CultureInfo.InvariantCulture),
                    IsFuture: month > todayIst.Month));
            }
        }
        else
        {
            var daysInMonth = DateTime.DaysInMonth(todayIst.Year, todayIst.Month);
            for (var day = 1; day <= daysInMonth; day++)
            {
                var date = new DateOnly(todayIst.Year, todayIst.Month, day);
                var key = day.ToString("00", CultureInfo.InvariantCulture);
                columns.Add(new EnterpriseHeatmapColumnDto(
                    Key: key,
                    Label: day.ToString(CultureInfo.InvariantCulture),
                    FullLabel: date.ToString("dd MMM yyyy", CultureInfo.InvariantCulture),
                    IsFuture: date > todayIst));
            }
        }

        var rows = new List<EnterpriseHeatmapRowDto>(zones.Count);
        decimal? minObserved = null;
        decimal maxObserved = 0m;
        var hasData = false;

        foreach (var zone in zones)
        {
            var cells = new List<EnterpriseHeatmapCellDto>(columns.Count);
            decimal zoneTotal = 0m;

            foreach (var col in columns)
            {
                if (col.IsFuture)
                {
                    cells.Add(new EnterpriseHeatmapCellDto(col.Key, null, "future"));
                    continue;
                }

                if (zoneBucketTotals.TryGetValue((zone.ZoneId, col.Key), out var rawTotal))
                {
                    var rounded = ReportingTimeHelper.Round2(rawTotal);
                    zoneTotal += rounded;
                    hasData = true;
                    minObserved = minObserved.HasValue ? Math.Min(minObserved.Value, rounded) : rounded;
                    maxObserved = Math.Max(maxObserved, rounded);
                    cells.Add(new EnterpriseHeatmapCellDto(
                        col.Key,
                        rounded,
                        rounded <= 0m ? "zero" : "data"));
                }
                else
                {
                    cells.Add(new EnterpriseHeatmapCellDto(col.Key, null, "missing"));
                }
            }

            rows.Add(new EnterpriseHeatmapRowDto(
                ZoneId: zone.ZoneId,
                ZoneName: zone.ZoneName,
                Status: zone.Status,
                TotalConsumptionKwh: ReportingTimeHelper.Round2(zoneTotal),
                Cells: cells));
        }

        var orderedRows = rows
            .OrderByDescending(r => r.TotalConsumptionKwh)
            .ThenBy(r => r.ZoneName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var periodLabel = isYear
            ? todayIst.Year.ToString(CultureInfo.InvariantCulture)
            : todayIst.ToString("MMMM yyyy", CultureInfo.InvariantCulture);

        return new EnterpriseHeatmapDto(
            Period: normalizedPeriod,
            Year: todayIst.Year,
            Month: isYear ? null : todayIst.Month,
            PeriodLabel: periodLabel,
            AsOfDate: todayIst,
            Unit: ConsumptionUnit,
            MinConsumptionKwh: minObserved ?? 0m,
            MaxConsumptionKwh: maxObserved,
            HasData: hasData,
            Columns: columns,
            Rows: orderedRows);
    }
}
