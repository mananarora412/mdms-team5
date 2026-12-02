using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class MeterReadingsController(IMeterReadingReadService readingService, ICorePagedReadService coreReadService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetMeterReadings(CancellationToken cancellationToken)
        => Ok(await readingService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<MeterReadingListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMeterReadingsPaged(
        [FromQuery] MeterReadingPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await readingService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetMeterReading(long id, CancellationToken cancellationToken)
    {
        var reading = await readingService.GetByIdAsync(id, cancellationToken);
        return reading is null ? NotFound(new { message = "Meter reading not found" }) : Ok(reading);
    }

    [HttpGet("meter/{meterId:int}")]
    public async Task<IActionResult> GetReadingsByMeter(int meterId, CancellationToken cancellationToken)
        => Ok(await readingService.GetByMeterAsync(meterId, cancellationToken));

    [HttpGet("paged")]
    public async Task<IActionResult> GetPaged([FromQuery] MDMS.Application.DTOs.CorePagedQuery query, CancellationToken ct)
    {
        try { return Ok(await coreReadService.GetReadingsAsync(query, ct)); }
        catch (ArgumentException ex) { ModelState.AddModelError("query", ex.Message); return ValidationProblem(ModelState); }
    }
}
