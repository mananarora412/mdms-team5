
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class MetersController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public MetersController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/meters
    [HttpGet]
    public async Task<IActionResult> GetMeters()
    {
        var meters = await _context.Meters
            .AsNoTracking()
            .Select(m => new
            {
                m.MeterId,
                m.MeterNumber,
                m.OwnerUserId,
                m.ZoneId,
                m.Address,
                m.Status,
                m.InstalledDate,
                m.TariffCategory,
                m.LastReading
            })
            .ToListAsync();

        return Ok(meters);
    }

    // GET: api/meters/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetMeter(int id)
    {
        var meter = await _context.Meters
            .AsNoTracking()
            .Where(m => m.MeterId == id)
            .Select(m => new
            {
                m.MeterId,
                m.MeterNumber,
                m.OwnerUserId,
                m.ZoneId,
                m.Address,
                m.Status,
                m.InstalledDate,
                m.TariffCategory,
                m.LastReading
            })
            .FirstOrDefaultAsync();

        if (meter == null)
        {
            return NotFound(new { message = "Meter not found" });
        }

        return Ok(meter);
    }

    // GET: api/meters/zone/1
    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetMetersByZone(int zoneId)
    {
        var meters = await _context.Meters
            .AsNoTracking()
            .Where(m => m.ZoneId == zoneId)
            .Select(m => new
            {
                m.MeterId,
                m.MeterNumber,
                m.OwnerUserId,
                m.ZoneId,
                m.Address,
                m.Status,
                m.InstalledDate,
                m.TariffCategory,
                m.LastReading
            })
            .ToListAsync();

        return Ok(meters);
    }

    // GET: api/meters/user/1
    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetMetersByUser(int userId)
    {
        var meters = await _context.Meters
            .AsNoTracking()
            .Where(m => m.OwnerUserId == userId)
            .Select(m => new
            {
                m.MeterId,
                m.MeterNumber,
                m.OwnerUserId,
                m.ZoneId,
                m.Address,
                m.Status,
                m.InstalledDate,
                m.TariffCategory,
                m.LastReading
            })
            .ToListAsync();

        return Ok(meters);
    }
}
