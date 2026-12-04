using System.ComponentModel.DataAnnotations;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/reports")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
public class ReportsController(IReportReadService reportService) : ControllerBase
{
    private static readonly HashSet<string> AllowedZoneUsageSortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "meterNumber",
        "ownerName",
        "status",
        "tariffCategory",
        "totalConsumptionKwh",
        "averageDailyKwh",
        "readingCount",
        "lastReadingAt"
    };

    private static readonly HashSet<string> AllowedComparisonRanges = new(StringComparer.OrdinalIgnoreCase)
    {
        "Week", "Month", "Year"
    };

    [HttpGet("zone-usage")]
    [ProducesResponseType(typeof(ZoneUsageReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneUsageReportDto>> GetZoneUsageReport(
        [FromQuery, Required, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int? meterId,
        [FromQuery] int? userId,
        [FromQuery] PagedQuery pagedQuery,
        CancellationToken cancellationToken)
    {
        if (from.HasValue != to.HasValue)
        {
            ModelState.AddModelError(nameof(from), "Both 'from' and 'to' must be provided together.");
        }
        else if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            ModelState.AddModelError(nameof(from), "'from' date cannot be later than 'to' date.");
        }

        if (meterId.HasValue && meterId.Value < 1)
        {
            ModelState.AddModelError(nameof(meterId), "meterId must be a positive integer.");
        }

        if (userId.HasValue && userId.Value < 1)
        {
            ModelState.AddModelError(nameof(userId), "userId must be a positive integer.");
        }

        if (!string.IsNullOrWhiteSpace(pagedQuery.SortBy)
            && !AllowedZoneUsageSortFields.Contains(pagedQuery.SortBy.Trim()))
        {
            ModelState.AddModelError(
                nameof(pagedQuery.SortBy),
                $"sortBy must be one of: {string.Join(", ", AllowedZoneUsageSortFields)}.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var report = await reportService.GetZoneUsageReportAsync(
            zoneId!.Value,
            from,
            to,
            meterId,
            userId,
            pagedQuery,
            cancellationToken);

        return report is null ? NotFound(new { message = "Zone or scoped resource not found" }) : Ok(report);
    }

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("zone-comparison")]
    [ProducesResponseType(typeof(ZoneComparisonReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ZoneComparisonReportDto>> GetZoneComparisonReport(
        [FromQuery] string? timeRange,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var effectiveRange = string.IsNullOrWhiteSpace(timeRange) ? "Month" : timeRange.Trim();
        if (!AllowedComparisonRanges.Contains(effectiveRange))
        {
            ModelState.AddModelError(nameof(timeRange), "timeRange must be one of: Week, Month, Year.");
        }

        if (from.HasValue != to.HasValue)
        {
            ModelState.AddModelError(nameof(from), "Both 'from' and 'to' must be provided together.");
        }
        else if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            ModelState.AddModelError(nameof(from), "'from' date cannot be later than 'to' date.");
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        return Ok(await reportService.GetZoneComparisonReportAsync(effectiveRange, from, to, cancellationToken));
    }
}
