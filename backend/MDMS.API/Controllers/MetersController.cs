using System.ComponentModel.DataAnnotations;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class MetersController(IMeterReadService meterService, ICorePagedReadService coreReadService) : ControllerBase
{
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

    [HttpGet("zone/{zoneId:int}")]
    public async Task<IActionResult> GetMetersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await meterService.GetByZoneAsync(zoneId, cancellationToken));

    [HttpGet("user/{userId:int}")]
    public async Task<IActionResult> GetMetersByUser(int userId, CancellationToken cancellationToken)
        => Ok(await meterService.GetByUserAsync(userId, cancellationToken));

    [HttpGet("paged")]
    public async Task<IActionResult> GetPaged([FromQuery] MDMS.Application.DTOs.CorePagedQuery query, CancellationToken ct)
        => await CoreQueryResult(async () => await coreReadService.GetMetersAsync(query, ct));

    [HttpGet("{id:int}/details")]
    public async Task<IActionResult> GetDetails(int id, CancellationToken ct)
    {
        var result = await coreReadService.GetMeterDetailsAsync(id, ct);
        return result is null ? NotFound(new { message = "Meter not found" }) : Ok(result);
    }

    private async Task<IActionResult> CoreQueryResult<T>(Func<Task<T>> query)
    {
        try { return Ok(await query()); }
        catch (ArgumentException ex) { ModelState.AddModelError("query", ex.Message); return ValidationProblem(ModelState); }
    }
}
