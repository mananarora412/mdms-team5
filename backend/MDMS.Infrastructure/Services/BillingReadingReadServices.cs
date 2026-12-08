using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class BillReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IBillReadService
{
    public async Task<IReadOnlyList<BillDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.Bills
            .AsNoTracking()
            .OrderByDescending(b => b.BillingMonth)
            .ThenByDescending(b => b.BillId)
            .Select(b => new BillDto(
                b.BillId,
                b.UserId,
                b.BillingMonth,
                b.TotalAmount,
                b.DueDate,
                b.Status,
                b.PaidOn,
                b.CreatedAt,
                b.MeterId,
                b.Meter.MeterNumber,
                b.TariffMode,
                b.Currency))
            .ToListAsync(cancellationToken);
    }

    public async Task<BillDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Bills.AsNoTracking().Where(b => b.BillId == id);

        if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(b => b.Meter.ZoneId == zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            query = query.Where(b => b.UserId == currentUser.UserId);
        }

        return await query
            .Select(b => new BillDto(
                b.BillId,
                b.UserId,
                b.BillingMonth,
                b.TotalAmount,
                b.DueDate,
                b.Status,
                b.PaidOn,
                b.CreatedAt,
                b.MeterId,
                b.Meter.MeterNumber,
                b.TariffMode,
                b.Currency))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BillDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.Bills.AsNoTracking().Where(b => b.UserId == userId);

        if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, userId);
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(b => b.Meter.ZoneId == zoneId);
        }

        return await query
            .OrderByDescending(b => b.BillingMonth)
            .ThenByDescending(b => b.BillId)
            .Select(b => new BillDto(
                b.BillId,
                b.UserId,
                b.BillingMonth,
                b.TotalAmount,
                b.DueDate,
                b.Status,
                b.PaidOn,
                b.CreatedAt,
                b.MeterId,
                b.Meter.MeterNumber,
                b.TariffMode,
                b.Currency))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<BillListItemDto>>> GetPagedAsync(
        BillPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveZoneId = query.ZoneId;
        var effectiveUserId = query.UserId;

        if (currentUser is { IsZoneAdmin: true })
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, query.ZoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RejectForeignZoneParameter(currentUser, query.ZoneId);
            effectiveUserId = AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, query.UserId);
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<PagedResult<BillListItemDto>>.NotFound("Zone not found");
            }
        }

        if (effectiveUserId.HasValue)
        {
            var userZone = await context.Users
                .AsNoTracking()
                .Where(u => u.Id == effectiveUserId.Value)
                .Select(u => new { UserId = u.Id, u.ZoneId })
                .FirstOrDefaultAsync(cancellationToken);

            if (userZone is null)
            {
                return ScopedReadResult<PagedResult<BillListItemDto>>.NotFound("User not found");
            }

            if (effectiveZoneId.HasValue && userZone.ZoneId != effectiveZoneId.Value)
            {
                return ScopedReadResult<PagedResult<BillListItemDto>>.NotFound("User not found in the specified zone");
            }
        }

        var baseQuery = context.Bills.AsNoTracking();

        if (effectiveUserId.HasValue)
        {
            baseQuery = baseQuery.Where(b => b.UserId == effectiveUserId.Value);
        }

        if (effectiveZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(b => b.Meter.ZoneId == effectiveZoneId.Value);
        }

        if (query.MeterId.HasValue)
        {
            baseQuery = baseQuery.Where(b => b.MeterId == query.MeterId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(b => EF.Functions.ILike(b.Status, status));
        }

        if (query.From.HasValue)
        {
            baseQuery = baseQuery.Where(b => b.BillingMonth >= query.From.Value);
        }

        if (query.To.HasValue)
        {
            baseQuery = baseQuery.Where(b => b.BillingMonth <= query.To.Value);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            var hasBillId = int.TryParse(search, out var parsedBillId);
            baseQuery = baseQuery.Where(b =>
                (hasBillId && b.BillId == parsedBillId)
                || EF.Functions.ILike(b.User.FullName, pattern)
                || EF.Functions.ILike(b.Meter.MeterNumber, pattern)
                || EF.Functions.ILike(b.Status, pattern)
                || (b.User.Zone != null && EF.Functions.ILike(b.User.Zone.ZoneName, pattern)));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir, defaultDesc: true);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "billid" => desc
                ? baseQuery.OrderByDescending(b => b.BillId)
                : baseQuery.OrderBy(b => b.BillId),
            "totalamount" => desc
                ? baseQuery.OrderByDescending(b => b.TotalAmount).ThenByDescending(b => b.BillId)
                : baseQuery.OrderBy(b => b.TotalAmount).ThenBy(b => b.BillId),
            "duedate" => desc
                ? baseQuery.OrderByDescending(b => b.DueDate).ThenByDescending(b => b.BillId)
                : baseQuery.OrderBy(b => b.DueDate).ThenBy(b => b.BillId),
            "status" => desc
                ? baseQuery.OrderByDescending(b => b.Status).ThenByDescending(b => b.BillId)
                : baseQuery.OrderBy(b => b.Status).ThenBy(b => b.BillId),
            "paidon" => desc
                ? baseQuery.OrderByDescending(b => b.PaidOn).ThenByDescending(b => b.BillId)
                : baseQuery.OrderBy(b => b.PaidOn).ThenBy(b => b.BillId),
            "customername" => desc
                ? baseQuery.OrderByDescending(b => b.User.FullName).ThenByDescending(b => b.BillId)
                : baseQuery.OrderBy(b => b.User.FullName).ThenBy(b => b.BillId),
            _ => desc
                ? baseQuery.OrderByDescending(b => b.BillingMonth).ThenByDescending(b => b.BillId)
                : baseQuery.OrderBy(b => b.BillingMonth).ThenBy(b => b.BillId)
        };

        var projected = ordered.Select(b => new BillListItemDto(
            b.BillId,
            b.UserId,
            b.User.FullName,
            b.Meter.ZoneId,
            b.User.Zone != null ? b.User.Zone.ZoneName : null,
            b.BillingMonth,
            b.TotalAmount,
            b.DueDate,
            b.Status,
            b.PaidOn,
            b.CreatedAt,
            b.TotalConsumption,
            b.BillDays.Count,
            b.MeterId,
            b.Meter.MeterNumber,
            b.TariffMode,
            b.EnergyCharge,
            b.FixedCharge,
            b.TaxAmount,
            b.LateFee,
            b.Currency));

        return ScopedReadResult<PagedResult<BillListItemDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }

    public async Task<BillDetailDto?> GetDetailsAsync(
        int id,
        int? userId = null,
        int? zoneId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (currentUser is { IsZoneAdmin: true })
        {
            zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RejectForeignZoneParameter(currentUser, zoneId);
            userId = AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, userId);
        }

        var billQuery = context.Bills
            .AsNoTracking()
            .Where(b => b.BillId == id);

        if (userId.HasValue)
        {
            billQuery = billQuery.Where(b => b.UserId == userId.Value);
        }

        if (zoneId.HasValue)
        {
            billQuery = billQuery.Where(b => b.Meter.ZoneId == zoneId.Value);
        }

        var bill = await billQuery
            .Select(b => new
            {
                b.BillId,
                b.MeterId,
                b.Meter.MeterNumber,
                b.UserId,
                CustomerName = b.User.FullName,
                CustomerEmail = b.User.Email ?? string.Empty,
                CustomerPhone = b.User.PhoneNumber,
                ZoneId = (int?)b.Meter.ZoneId,
                ZoneName = b.User.Zone != null ? b.User.Zone.ZoneName : null,
                b.BillingMonth,
                b.BillingPeriodStart,
                b.BillingPeriodEnd,
                b.TotalConsumption,
                b.TariffMode,
                b.TariffSnapshotJson,
                b.EnergyCharge,
                b.FixedCharge,
                b.TaxAmount,
                b.LateFee,
                b.TotalAmount,
                b.Currency,
                b.DueDate,
                b.Status,
                b.PaidOn,
                b.CreatedAt,
                b.GeneratedAtUtc,
                b.LateFeeAppliedAtUtc
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (bill is null)
        {
            return null;
        }

        var billDays = await context.BillDays
            .AsNoTracking()
            .Where(d => d.BillId == id)
            .OrderBy(d => d.ReadingDate)
            .ThenBy(d => d.BillDayId)
            .Select(d => new BillDayDto(
                d.BillDayId,
                d.BillId,
                d.ReadingDate,
                d.MeterReading,
                d.Consumption,
                d.Cost))
            .ToListAsync(cancellationToken);

        var persistedCurrency = string.IsNullOrWhiteSpace(bill.Currency) ? "INR" : bill.Currency.Trim();

        return new BillDetailDto(
            bill.BillId,
            bill.UserId,
            bill.CustomerName,
            bill.CustomerEmail,
            bill.CustomerPhone,
            bill.ZoneId,
            bill.ZoneName,
            bill.BillingMonth,
            bill.TotalAmount,
            bill.DueDate,
            bill.Status,
            bill.PaidOn,
            bill.CreatedAt,
            bill.TotalConsumption,
            persistedCurrency,
            [bill.MeterNumber],
            billDays,
            bill.MeterId,
            bill.MeterNumber,
            bill.BillingPeriodStart,
            bill.BillingPeriodEnd,
            bill.TariffMode,
            bill.TariffSnapshotJson,
            bill.EnergyCharge,
            bill.FixedCharge,
            bill.TaxAmount,
            bill.LateFee,
            bill.GeneratedAtUtc,
            bill.LateFeeAppliedAtUtc);
    }
}

public sealed class BillDayReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IBillDayReadService
{
    public async Task<IReadOnlyList<BillDayDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.BillDays
            .AsNoTracking()
            .OrderBy(b => b.BillId)
            .ThenBy(b => b.ReadingDate)
            .ThenBy(b => b.BillDayId)
            .Select(b => new BillDayDto(b.BillDayId, b.BillId, b.ReadingDate, b.MeterReading, b.Consumption, b.Cost))
            .ToListAsync(cancellationToken);
    }

    public async Task<BillDayDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.BillDays.AsNoTracking().Where(b => b.BillDayId == id);

        if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(b => b.Bill.User.ZoneId == zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            query = query.Where(b => b.Bill.UserId == currentUser.UserId);
        }

        return await query
            .Select(b => new BillDayDto(b.BillDayId, b.BillId, b.ReadingDate, b.MeterReading, b.Consumption, b.Cost))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BillDayDto>> GetByBillAsync(int billId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.BillDays.AsNoTracking().Where(b => b.BillId == billId);

        if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(b => b.Bill.User.ZoneId == zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            query = query.Where(b => b.Bill.UserId == currentUser.UserId);
        }

        return await query
            .OrderBy(b => b.ReadingDate)
            .ThenBy(b => b.BillDayId)
            .Select(b => new BillDayDto(b.BillDayId, b.BillId, b.ReadingDate, b.MeterReading, b.Consumption, b.Cost))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<BillDayDto>>> GetPagedAsync(
        BillDayPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        int? scopedZoneId = null;
        int? scopedUserId = null;

        if (currentUser is { IsZoneAdmin: true })
        {
            scopedZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
        }
        else if (currentUser is { IsConsumer: true })
        {
            scopedUserId = currentUser.UserId;
        }

        if (query.BillId.HasValue)
        {
            var billQuery = context.Bills.AsNoTracking().Where(b => b.BillId == query.BillId.Value);
            if (scopedZoneId.HasValue)
            {
                billQuery = billQuery.Where(b => b.User.ZoneId == scopedZoneId.Value);
            }
            if (scopedUserId.HasValue)
            {
                billQuery = billQuery.Where(b => b.UserId == scopedUserId.Value);
            }

            var billExists = await billQuery.AnyAsync(cancellationToken);
            if (!billExists)
            {
                return ScopedReadResult<PagedResult<BillDayDto>>.NotFound("Bill not found");
            }
        }

        var baseQuery = context.BillDays.AsNoTracking();

        if (scopedZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.Bill.User.ZoneId == scopedZoneId.Value);
        }

        if (scopedUserId.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.Bill.UserId == scopedUserId.Value);
        }

        if (query.BillId.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.BillId == query.BillId.Value);
        }

        if (query.From.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.ReadingDate >= query.From.Value);
        }

        if (query.To.HasValue)
        {
            baseQuery = baseQuery.Where(d => d.ReadingDate <= query.To.Value);
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "billdayid" => desc
                ? baseQuery.OrderByDescending(d => d.BillDayId)
                : baseQuery.OrderBy(d => d.BillDayId),
            "consumption" => desc
                ? baseQuery.OrderByDescending(d => d.Consumption).ThenBy(d => d.BillDayId)
                : baseQuery.OrderBy(d => d.Consumption).ThenBy(d => d.BillDayId),
            "cost" => desc
                ? baseQuery.OrderByDescending(d => d.Cost).ThenBy(d => d.BillDayId)
                : baseQuery.OrderBy(d => d.Cost).ThenBy(d => d.BillDayId),
            _ => desc
                ? baseQuery.OrderByDescending(d => d.ReadingDate).ThenBy(d => d.BillDayId)
                : baseQuery.OrderBy(d => d.ReadingDate).ThenBy(d => d.BillDayId)
        };

        var projected = ordered.Select(d => new BillDayDto(
            d.BillDayId,
            d.BillId,
            d.ReadingDate,
            d.MeterReading,
            d.Consumption,
            d.Cost));

        return ScopedReadResult<PagedResult<BillDayDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }
}

public sealed class MeterReadingReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService) : IMeterReadingReadService
{
    public async Task<IReadOnlyList<MeterReadingDto>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!currentUser.IsEnterpriseAdmin)
        {
            throw new MDMS.Application.Exceptions.ForbiddenAccessException();
        }

        return await context.MeterReadings
            .AsNoTracking()
            .OrderByDescending(r => r.ReadingTime)
            .ThenByDescending(r => r.ReadingId)
            .Select(r => new MeterReadingDto(r.ReadingId, r.MeterId, r.ReadingTime, r.ReadingValue, r.Consumption))
            .ToListAsync(cancellationToken);
    }

    public async Task<MeterReadingDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.MeterReadings.AsNoTracking().Where(r => r.ReadingId == id);

        if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(r => r.Meter.ZoneId == zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            query = query.Where(r => r.Meter.OwnerUserId == currentUser.UserId);
        }

        return await query
            .Select(r => new MeterReadingDto(r.ReadingId, r.MeterId, r.ReadingTime, r.ReadingValue, r.Consumption))
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<MeterReadingDto>> GetByMeterAsync(int meterId, CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var query = context.MeterReadings.AsNoTracking().Where(r => r.MeterId == meterId);

        if (currentUser is { IsZoneAdmin: true })
        {
            var zoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            query = query.Where(r => r.Meter.ZoneId == zoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            query = query.Where(r => r.Meter.OwnerUserId == currentUser.UserId);
        }

        return await query
            .OrderBy(r => r.ReadingTime)
            .ThenBy(r => r.ReadingId)
            .Select(r => new MeterReadingDto(r.ReadingId, r.MeterId, r.ReadingTime, r.ReadingValue, r.Consumption))
            .ToListAsync(cancellationToken);
    }

    public async Task<ScopedReadResult<PagedResult<MeterReadingListItemDto>>> GetPagedAsync(
        MeterReadingPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveZoneId = query.ZoneId;
        var effectiveUserId = query.UserId;

        if (currentUser is { IsZoneAdmin: true })
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, query.ZoneId);
        }
        else if (currentUser is { IsConsumer: true })
        {
            AuthorizationScopeHelper.RejectForeignZoneParameter(currentUser, query.ZoneId);
            effectiveUserId = AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, query.UserId);
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<PagedResult<MeterReadingListItemDto>>.NotFound("Zone not found");
            }
        }

        if (effectiveUserId.HasValue)
        {
            var userExists = await context.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == effectiveUserId.Value, cancellationToken);
            if (!userExists)
            {
                return ScopedReadResult<PagedResult<MeterReadingListItemDto>>.NotFound("User not found");
            }
        }

        if (query.MeterId.HasValue)
        {
            var meter = await context.Meters
                .AsNoTracking()
                .Where(m => m.MeterId == query.MeterId.Value)
                .Select(m => new { m.MeterId, m.OwnerUserId, m.ZoneId })
                .FirstOrDefaultAsync(cancellationToken);

            if (meter is null)
            {
                return ScopedReadResult<PagedResult<MeterReadingListItemDto>>.NotFound("Meter not found");
            }

            if (effectiveUserId.HasValue && meter.OwnerUserId != effectiveUserId.Value)
            {
                return ScopedReadResult<PagedResult<MeterReadingListItemDto>>.NotFound("Meter not found for the specified user");
            }

            if (effectiveZoneId.HasValue && meter.ZoneId != effectiveZoneId.Value)
            {
                return ScopedReadResult<PagedResult<MeterReadingListItemDto>>.NotFound("Meter not found in the specified zone");
            }
        }

        var baseQuery =
            from r in context.MeterReadings.AsNoTracking()
            join m in context.Meters.AsNoTracking() on r.MeterId equals m.MeterId
            join u in context.Users.AsNoTracking() on m.OwnerUserId equals u.Id
            join z in context.Zones.AsNoTracking() on m.ZoneId equals z.ZoneId
            select new { r, m, OwnerName = u.FullName, ZoneName = z.ZoneName };

        if (query.MeterId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.r.MeterId == query.MeterId.Value);
        }

        if (effectiveUserId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.m.OwnerUserId == effectiveUserId.Value);
        }

        if (effectiveZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(x => x.m.ZoneId == effectiveZoneId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Source))
        {
            var source = query.Source.Trim();
            baseQuery = baseQuery.Where(x => x.r.Source != null && EF.Functions.ILike(x.r.Source, source));
        }

        if (query.From.HasValue)
        {
            var fromUtc = ReportingTimeHelper.IstDayStartUtc(query.From.Value);
            baseQuery = baseQuery.Where(x => x.r.ReadingTime >= fromUtc);
        }

        if (query.To.HasValue)
        {
            var toExclusiveUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(query.To.Value);
            baseQuery = baseQuery.Where(x => x.r.ReadingTime < toExclusiveUtc);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(x =>
                EF.Functions.ILike(x.m.MeterNumber, pattern)
                || EF.Functions.ILike(x.OwnerName, pattern)
                || (x.r.Source != null && EF.Functions.ILike(x.r.Source, pattern))
                || (x.r.Notes != null && EF.Functions.ILike(x.r.Notes, pattern)));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir, defaultDesc: true);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "readingid" => desc
                ? baseQuery.OrderByDescending(x => x.r.ReadingId)
                : baseQuery.OrderBy(x => x.r.ReadingId),
            "readingvalue" => desc
                ? baseQuery.OrderByDescending(x => x.r.ReadingValue).ThenByDescending(x => x.r.ReadingId)
                : baseQuery.OrderBy(x => x.r.ReadingValue).ThenBy(x => x.r.ReadingId),
            "consumption" => desc
                ? baseQuery.OrderByDescending(x => x.r.Consumption).ThenByDescending(x => x.r.ReadingId)
                : baseQuery.OrderBy(x => x.r.Consumption).ThenBy(x => x.r.ReadingId),
            "meternumber" => desc
                ? baseQuery.OrderByDescending(x => x.m.MeterNumber).ThenByDescending(x => x.r.ReadingId)
                : baseQuery.OrderBy(x => x.m.MeterNumber).ThenBy(x => x.r.ReadingId),
            _ => desc
                ? baseQuery.OrderByDescending(x => x.r.ReadingTime).ThenByDescending(x => x.r.ReadingId)
                : baseQuery.OrderBy(x => x.r.ReadingTime).ThenBy(x => x.r.ReadingId)
        };

        var projected = ordered.Select(x => new MeterReadingListItemDto(
            x.r.ReadingId,
            x.r.MeterId,
            x.m.MeterNumber,
            x.m.OwnerUserId,
            x.OwnerName,
            x.m.ZoneId,
            x.ZoneName,
            x.r.ReadingTime,
            x.r.ReadingValue,
            x.r.Consumption,
            x.r.Source,
            x.r.Notes));

        return ScopedReadResult<PagedResult<MeterReadingListItemDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }
}
