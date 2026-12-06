using System.ComponentModel.DataAnnotations;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/reports")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public class ReportsController(
    IReportReadService reportService,
    IDocumentExportService exportService) : ControllerBase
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

    private static readonly HashSet<string> AllowedMeterUsageSortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        "readingTime", "readingValue", "consumption", "source"
    };

    private static readonly HashSet<string> AllowedExportFormats = new(StringComparer.OrdinalIgnoreCase)
    {
        "csv", "pdf"
    };

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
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

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpGet("zone-usage/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportZoneUsageReport(
        [FromQuery, Required, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] int? meterId,
        [FromQuery] int? userId,
        [FromQuery] string? format,
        [FromQuery] PagedQuery pagedQuery,
        CancellationToken cancellationToken)
    {
        ValidateDateRange(from, to);
        if (meterId.HasValue && meterId.Value < 1)
            ModelState.AddModelError(nameof(meterId), "meterId must be a positive integer.");
        if (userId.HasValue && userId.Value < 1)
            ModelState.AddModelError(nameof(userId), "userId must be a positive integer.");
        if (!string.IsNullOrWhiteSpace(pagedQuery.SortBy)
            && !AllowedZoneUsageSortFields.Contains(pagedQuery.SortBy.Trim()))
        {
            ModelState.AddModelError(nameof(pagedQuery.SortBy),
                $"sortBy must be one of: {string.Join(", ", AllowedZoneUsageSortFields)}.");
        }

        var effectiveFormat = NormalizeExportFormat(format);
        if (effectiveFormat is null)
            ModelState.AddModelError(nameof(format), "format must be one of: csv, pdf.");

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var result = await exportService.ExportZoneUsageAsync(
            zoneId!.Value, from, to, meterId, userId, pagedQuery, effectiveFormat!, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
    [HttpGet("meter-usage")]
    [ProducesResponseType(typeof(MeterUsageReportDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterUsageReportDto>> GetMeterUsageReport(
        [FromQuery, Required, Range(1, int.MaxValue, ErrorMessage = "meterId must be a positive integer.")] int? meterId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] PagedQuery pagedQuery,
        CancellationToken cancellationToken)
    {
        ValidateDateRange(from, to);
        if (!string.IsNullOrWhiteSpace(pagedQuery.SortBy)
            && !AllowedMeterUsageSortFields.Contains(pagedQuery.SortBy.Trim()))
        {
            ModelState.AddModelError(nameof(pagedQuery.SortBy),
                $"sortBy must be one of: {string.Join(", ", AllowedMeterUsageSortFields)}.");
        }

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var report = await reportService.GetMeterUsageReportAsync(
            meterId!.Value, from, to, pagedQuery, cancellationToken);
        return report is null ? NotFound(new { message = "Meter not found" }) : Ok(report);
    }

    [Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
    [HttpGet("meter-usage/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportMeterUsageReport(
        [FromQuery, Required, Range(1, int.MaxValue, ErrorMessage = "meterId must be a positive integer.")] int? meterId,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? format,
        [FromQuery] PagedQuery pagedQuery,
        CancellationToken cancellationToken)
    {
        ValidateDateRange(from, to);
        if (!string.IsNullOrWhiteSpace(pagedQuery.SortBy)
            && !AllowedMeterUsageSortFields.Contains(pagedQuery.SortBy.Trim()))
        {
            ModelState.AddModelError(nameof(pagedQuery.SortBy),
                $"sortBy must be one of: {string.Join(", ", AllowedMeterUsageSortFields)}.");
        }

        var effectiveFormat = NormalizeExportFormat(format);
        if (effectiveFormat is null)
            ModelState.AddModelError(nameof(format), "format must be one of: csv, pdf.");

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var result = await exportService.ExportMeterUsageAsync(
            meterId!.Value, from, to, pagedQuery, effectiveFormat!, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("zone-comparison/export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ExportZoneComparisonReport(
        [FromQuery] string? timeRange,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        [FromQuery] string? format,
        [FromQuery] int? zoneId,
        CancellationToken cancellationToken)
    {
        var effectiveRange = string.IsNullOrWhiteSpace(timeRange) ? "Month" : timeRange.Trim();
        if (!AllowedComparisonRanges.Contains(effectiveRange))
            ModelState.AddModelError(nameof(timeRange), "timeRange must be one of: Week, Month, Year.");

        ValidateDateRange(from, to);
        if (zoneId is <= 0)
            ModelState.AddModelError(nameof(zoneId), "zoneId must be a positive integer.");

        var effectiveFormat = NormalizeExportFormat(format);
        if (effectiveFormat is null)
            ModelState.AddModelError(nameof(format), "format must be one of: csv, pdf.");

        if (!ModelState.IsValid)
            return ValidationProblem(ModelState);

        var file = await exportService.ExportZoneComparisonAsync(
            effectiveRange, from, to, effectiveFormat!, zoneId, cancellationToken);
        return File(file.Content, file.ContentType, file.FileName);
    }

    private void ValidateDateRange(DateOnly? from, DateOnly? to)
    {
        if (from.HasValue != to.HasValue)
        {
            ModelState.AddModelError(nameof(from), "Both 'from' and 'to' must be provided together.");
        }
        else if (from.HasValue && to.HasValue && from.Value > to.Value)
        {
            ModelState.AddModelError(nameof(from), "'from' date cannot be later than 'to' date.");
        }
    }

    private static string? NormalizeExportFormat(string? format)
    {
        var trimmed = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
        return AllowedExportFormats.Contains(trimmed) ? trimmed : null;
    }
}
