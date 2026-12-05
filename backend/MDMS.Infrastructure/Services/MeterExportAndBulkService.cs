using System.Globalization;
using System.Text;
using MDMS.Application.DTOs;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

public sealed class MeterExportAndBulkService(
    MdmsDbContext dbContext,
    IMeterReadService meterReadService,
    ICurrentUserService currentUserService,
    IAuditWriter auditWriter) : IMeterExportAndBulkService
{
    public async Task<ScopedReadResult<byte[]>> ExportMetersCsvAsync(
        MeterPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        var filteredResult = await meterReadService.GetAllFilteredAsync(query, cancellationToken);
        if (filteredResult.Value is null)
        {
            return ScopedReadResult<byte[]>.NotFound(filteredResult.NotFoundMessage!);
        }

        string[] headers =
        [
            "MeterId",
            "MeterNumber",
            "OwnerUserId",
            "OwnerName",
            "ZoneId",
            "ZoneName",
            "Address",
            "Status",
            "InstalledDate",
            "TariffCategory",
            "LastReading"
        ];

        var rows = filteredResult.Value.Select(m => new string?[]
        {
            m.MeterId.ToString(CultureInfo.InvariantCulture),
            m.MeterNumber,
            m.OwnerUserId.ToString(CultureInfo.InvariantCulture),
            m.OwnerName,
            m.ZoneId.ToString(CultureInfo.InvariantCulture),
            m.ZoneName,
            m.Address,
            m.Status,
            m.InstalledDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            m.TariffCategory,
            m.LastReading?.ToString(CultureInfo.InvariantCulture)
        });

        var csv = CsvUtility.WriteCsv(headers, rows);
        return ScopedReadResult<byte[]>.Ok(Encoding.UTF8.GetBytes(csv));
    }

    public async Task<MutationResult<BulkMeterDeactivationResponse>> BulkDeactivateAsync(
        BulkDeactivateMetersRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var actor = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (!actor.IsEnterpriseAdmin && !actor.IsZoneAdmin)
        {
            throw new ForbiddenAccessException();
        }

        var distinctIds = request.MeterIds.Distinct().ToList();
        var positiveIds = distinctIds.Where(id => id > 0).ToList();

        var metersById = await dbContext.Meters
            .Where(m => positiveIds.Contains(m.MeterId))
            .ToDictionaryAsync(m => m.MeterId, cancellationToken);

        var outcomes = new List<BulkMeterOutcome>(distinctIds.Count);
        var succeeded = 0;
        var skipped = 0;
        var failed = 0;

        var reasonNote = string.IsNullOrWhiteSpace(request.Reason)
            ? string.Empty
            : $" Reason: {request.Reason.Trim()}";

        foreach (var meterId in distinctIds)
        {
            if (meterId <= 0)
            {
                failed++;
                outcomes.Add(new BulkMeterOutcome(meterId, null, "Rejected", "invalid_id", "MeterId must be a positive integer."));
                continue;
            }

            if (!metersById.TryGetValue(meterId, out var meter))
            {
                failed++;
                outcomes.Add(new BulkMeterOutcome(meterId, null, "NotFound", "not_found", "Meter not found."));
                continue;
            }

            if (actor.IsZoneAdmin && (!actor.ZoneId.HasValue || meter.ZoneId != actor.ZoneId.Value))
            {
                failed++;
                outcomes.Add(new BulkMeterOutcome(
                    meterId,
                    meter.MeterNumber,
                    "Forbidden",
                    "forbidden",
                    "You do not have permission to deactivate a meter in another zone."));

                await auditWriter.WriteIndependentAsync(
                    new AuditEntry(
                        actor.UserId,
                        "Meter.Deactivate",
                        $"Meter:{meter.MeterId}",
                        "Rejected",
                        $"Cross-zone bulk deactivation rejected for meter '{meter.MeterNumber}'."),
                    cancellationToken);
                continue;
            }

            if (string.Equals(meter.Status, "Deactivated", StringComparison.OrdinalIgnoreCase))
            {
                skipped++;
                outcomes.Add(new BulkMeterOutcome(
                    meterId,
                    meter.MeterNumber,
                    "Skipped",
                    "already_deactivated",
                    "Meter is already deactivated."));
                continue;
            }

            meter.Status = "Deactivated";
            succeeded++;
            outcomes.Add(new BulkMeterOutcome(
                meterId,
                meter.MeterNumber,
                "Deactivated",
                null,
                "Meter deactivated successfully."));

            auditWriter.Add(new AuditEntry(
                actor.UserId,
                "Meter.Deactivate",
                $"Meter:{meter.MeterId}",
                "Success",
                $"Bulk deactivated meter '{meter.MeterNumber}'.{reasonNote}"));
        }

        if (succeeded > 0)
        {
            auditWriter.Add(new AuditEntry(
                actor.UserId,
                "Meter.BulkDeactivate",
                $"Meters:{succeeded}",
                "Success",
                $"Bulk deactivated {succeeded} meter(s) (skipped={skipped}, failed={failed}).{reasonNote}"));

            await dbContext.SaveChangesAsync(cancellationToken);
        }

        return MutationResult<BulkMeterDeactivationResponse>.Ok(new BulkMeterDeactivationResponse(
            distinctIds.Count,
            succeeded,
            skipped,
            failed,
            outcomes));
    }
}
