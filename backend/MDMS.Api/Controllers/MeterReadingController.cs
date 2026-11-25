
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class MeterReadingsController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public MeterReadingsController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/meterreadings
    [HttpGet]
    public async Task<IActionResult> GetMeterReadings()
    {
        var readings = await _context.MeterReadings
            .AsNoTracking()
            .OrderByDescending(r => r.ReadingTime)
            .Select(r => new
            {
                r.ReadingId,
                r.MeterId,
                r.ReadingTime,
                r.ReadingValue,
                r.Consumption
            })
            .ToListAsync();

        return Ok(readings);
    }

    // GET: api/meterreadings/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetMeterReading(long id)
    {
        var reading = await _context.MeterReadings
            .AsNoTracking()
            .Where(r => r.ReadingId == id)
            .Select(r => new
            {
                r.ReadingId,
                r.MeterId,
                r.ReadingTime,
                r.ReadingValue,
                r.Consumption
            })
            .FirstOrDefaultAsync();

        if (reading == null)
        {
            return NotFound(new { message = "Meter reading not found" });
        }

        return Ok(reading);
    }

    // GET: api/meterreadings/meter/1
    [HttpGet("meter/{meterId}")]
    public async Task<IActionResult> GetReadingsByMeter(int meterId)
    {
        var readings = await _context.MeterReadings
            .AsNoTracking()
            .Where(r => r.MeterId == meterId)
            .OrderBy(r => r.ReadingTime)
            .Select(r => new
            {
                r.ReadingId,
                r.MeterId,
                r.ReadingTime,
                r.ReadingValue,
                r.Consumption
            })
            .ToListAsync();

        return Ok(readings);
    }
}
