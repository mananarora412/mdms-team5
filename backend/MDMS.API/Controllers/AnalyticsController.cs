using System.ComponentModel.DataAnnotations;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/analytics")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public class AnalyticsController(IAnalyticsReadService analyticsService) : ControllerBase
{
    private static readonly HashSet<string> AllowedScopes = new(StringComparer.OrdinalIgnoreCase)
    {
        "user", "end-user", "zone", "meter", "enterprise"
    };

    private static readonly HashSet<string> AllowedTimeRanges = new(StringComparer.OrdinalIgnoreCase)
    {
        "Day", "Week", "Month", "Year"
    };

    private static readonly HashSet<string> AllowedGranularities = new(StringComparer.OrdinalIgnoreCase)
    {
        "hourly", "daily", "weekly", "monthly"
    };

    private static readonly HashSet<string> AllowedRoles = new(StringComparer.OrdinalIgnoreCase)
    {
        "EnterpriseAdmin", "ZoneAdmin", "Consumer"
    };

    [HttpGet("consumption")]
    [ProducesResponseType(typeof(ChartSeriesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ChartSeriesDto>> GetConsumptionAnalytics(
        [FromQuery, Required] string? scope,
        [FromQuery] int? scopeId,
        [FromQuery] int? meterId,
        [FromQuery] string? timeRange,
        [FromQuery] string? granularity,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        var normalizedScope = scope?.Trim();
        if (string.IsNullOrEmpty(normalizedScope) || !AllowedScopes.Contains(normalizedScope))
        {
            ModelState.AddModelError(nameof(scope), "scope must be one of: user, zone, meter, enterprise.");
        }

        if (!string.Equals(normalizedScope, "enterprise", StringComparison.OrdinalIgnoreCase))
        {
            if (!scopeId.HasValue || scopeId.Value < 1)
            {
                ModelState.AddModelError(nameof(scopeId), "scopeId must be a positive integer for the requested scope.");
            }
        }

        if (meterId.HasValue && meterId.Value < 1)
        {
            ModelState.AddModelError(nameof(meterId), "meterId must be a positive integer.");
        }

        if (string.Equals(normalizedScope, "meter", StringComparison.OrdinalIgnoreCase)
            && meterId.HasValue
            && scopeId.HasValue
            && meterId.Value != scopeId.Value)
        {
            ModelState.AddModelError(nameof(meterId), "When scope is 'meter', meterId cannot differ from scopeId.");
        }

        var effectiveRange = string.IsNullOrWhiteSpace(timeRange) ? "Week" : timeRange.Trim();
        if (!AllowedTimeRanges.Contains(effectiveRange))
        {
            ModelState.AddModelError(nameof(timeRange), "timeRange must be one of: Day, Week, Month, Year.");
        }

        if (!string.IsNullOrWhiteSpace(granularity) && !AllowedGranularities.Contains(granularity.Trim()))
        {
            ModelState.AddModelError(nameof(granularity), "granularity must be one of: hourly, daily, weekly, monthly.");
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

        var result = await analyticsService.GetConsumptionAnalyticsAsync(
            normalizedScope!,
            scopeId,
            meterId,
            effectiveRange,
            granularity,
            from,
            to,
            cancellationToken);

        return result is null ? NotFound(new { message = "Requested scope resource not found" }) : Ok(result);
    }

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("user-status")]
    [ProducesResponseType(typeof(UserStatusAnalyticsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<UserStatusAnalyticsDto>> GetUserStatusAnalytics(
        [FromQuery, Range(2000, 2100, ErrorMessage = "year must be between 2000 and 2100.")] int? year,
        [FromQuery] string? role,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(role) && !AllowedRoles.Contains(role.Trim()))
        {
            ModelState.AddModelError(nameof(role), "role must be one of: EnterpriseAdmin, ZoneAdmin, Consumer.");
            return ValidationProblem(ModelState);
        }

        var targetYear = year ?? DateTime.UtcNow.Year;
        return Ok(await analyticsService.GetUserStatusAnalyticsAsync(targetYear, role, cancellationToken));
    }

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpGet("meter-status")]
    [ProducesResponseType(typeof(MeterLifecycleAnalyticsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<MeterLifecycleAnalyticsDto>> GetMeterLifecycleAnalytics(
        [FromQuery, Range(2000, 2100, ErrorMessage = "year must be between 2000 and 2100.")] int? year,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        CancellationToken cancellationToken)
    {
        var result = await analyticsService.GetMeterLifecycleAnalyticsAsync(year, zoneId, cancellationToken);
        return result is null ? NotFound(new { message = "Zone not found" }) : Ok(result);
    }

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("enterprise/heatmap")]
    [ProducesResponseType(typeof(EnterpriseHeatmapDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<EnterpriseHeatmapDto>> GetEnterpriseConsumptionHeatmap(
        [FromQuery] string? period,
        CancellationToken cancellationToken)
    {
        var effectivePeriod = string.IsNullOrWhiteSpace(period) ? "Month" : period.Trim();
        if (!string.Equals(effectivePeriod, "Month", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(effectivePeriod, "Year", StringComparison.OrdinalIgnoreCase))
        {
            ModelState.AddModelError(nameof(period), "period must be one of: Month, Year.");
            return ValidationProblem(ModelState);
        }

        return Ok(await analyticsService.GetEnterpriseConsumptionHeatmapAsync(effectivePeriod, cancellationToken));
    }
}
