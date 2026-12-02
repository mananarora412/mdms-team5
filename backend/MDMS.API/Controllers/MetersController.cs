using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class MetersController(IMeterReadService meterService) : ControllerBase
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
}
