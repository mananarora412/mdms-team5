using System.ComponentModel.DataAnnotations;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public class MetersController(IMeterReadService meterService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    public async Task<IActionResult> GetMeters(CancellationToken cancellationToken)
        => Ok(await meterService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<MeterListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMetersPaged([FromQuery] MeterPagedQuery query, CancellationToken cancellationToken)
    {
        var result = await meterService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetMeter(int id, CancellationToken cancellationToken)
    {
        var meter = await meterService.GetByIdAsync(id, cancellationToken);
        return meter is null ? NotFound(new { message = "Meter not found" }) : Ok(meter);
    }

    [HttpGet("{id:int}/details")]
    [ProducesResponseType(typeof(MeterDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMeterDetails(
        int id,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "userId must be a positive integer.")] int? userId,
        CancellationToken cancellationToken)
    {
        var meter = await meterService.GetDetailsAsync(id, zoneId, userId, cancellationToken);
        return meter is null ? NotFound(new { message = "Meter not found" }) : Ok(meter);
    }

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpGet("zone/{zoneId:int}")]
    public async Task<IActionResult> GetMetersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await meterService.GetByZoneAsync(zoneId, cancellationToken));

    [HttpGet("user/{userId:int}")]
    public async Task<IActionResult> GetMetersByUser(int userId, CancellationToken cancellationToken)
        => Ok(await meterService.GetByUserAsync(userId, cancellationToken));
}
