using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class MeterReadingsController(IMeterReadingReadService readingService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetMeterReadings(CancellationToken cancellationToken)
        => Ok(await readingService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetMeterReading(long id, CancellationToken cancellationToken)
    {
        var reading = await readingService.GetByIdAsync(id, cancellationToken);
        return reading is null ? NotFound(new { message = "Meter reading not found" }) : Ok(reading);
    }

    [HttpGet("meter/{meterId}")]
    public async Task<IActionResult> GetReadingsByMeter(int meterId, CancellationToken cancellationToken)
        => Ok(await readingService.GetByMeterAsync(meterId, cancellationToken));
}
