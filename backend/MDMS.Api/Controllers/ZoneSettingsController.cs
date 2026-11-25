
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ZoneSettingsController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public ZoneSettingsController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/zonesettings
    [HttpGet]
    public async Task<IActionResult> GetZoneSettings()
    {
        var settings = await _context.ZoneSettings
            .AsNoTracking()
            .Select(s => new
            {
                s.SettingId,
                s.ZoneId,
                s.HighConsumptionThreshold,
                s.LowConsumptionThreshold,
                s.AbnormalReadingFrequency,
                s.InactiveMeterDuration,
                s.EmailNotifications,
                s.Smsnotifications
            })
            .ToListAsync();

        return Ok(settings);
    }

    // GET: api/zonesettings/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetZoneSetting(int id)
    {
        var setting = await _context.ZoneSettings
            .AsNoTracking()
            .Where(s => s.SettingId == id)
            .Select(s => new
            {
                s.SettingId,
                s.ZoneId,
                s.HighConsumptionThreshold,
                s.LowConsumptionThreshold,
                s.AbnormalReadingFrequency,
                s.InactiveMeterDuration,
                s.EmailNotifications,
                s.Smsnotifications
            })
            .FirstOrDefaultAsync();

        if (setting == null)
        {
            return NotFound(new { message = "Zone setting not found" });
        }

        return Ok(setting);
    }

    // GET: api/zonesettings/zone/1
    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetSettingsByZone(int zoneId)
    {
        var setting = await _context.ZoneSettings
            .AsNoTracking()
            .Where(s => s.ZoneId == zoneId)
            .Select(s => new
            {
                s.SettingId,
                s.ZoneId,
                s.HighConsumptionThreshold,
                s.LowConsumptionThreshold,
                s.AbnormalReadingFrequency,
                s.InactiveMeterDuration,
                s.EmailNotifications,
                s.Smsnotifications
            })
            .FirstOrDefaultAsync();

        if (setting == null)
        {
            return NotFound(new { message = "Settings not found for this zone" });
        }

        return Ok(setting);
    }
}
