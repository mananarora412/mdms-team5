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

    [HttpGet("{id}")]
    public async Task<IActionResult> GetMeter(int id, CancellationToken cancellationToken)
    {
        var meter = await meterService.GetByIdAsync(id, cancellationToken);
        return meter is null ? NotFound(new { message = "Meter not found" }) : Ok(meter);
    }

    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetMetersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await meterService.GetByZoneAsync(zoneId, cancellationToken));

    [HttpGet("user/{userId}")]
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
