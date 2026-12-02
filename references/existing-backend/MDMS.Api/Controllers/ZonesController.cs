using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ZonesController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public ZonesController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/zones
    [HttpGet]
    public async Task<IActionResult> GetZones()
    {
        var zones = await _context.Zones
            .AsNoTracking()
            .Select(z => new
            {
                z.ZoneId,
                z.ZoneName,
                z.Location,
                z.Pincode,
                z.Description,
                z.Status,
                z.CreatedAt,
                z.AdminUserId
            })
            .ToListAsync();

        return Ok(zones);
    }

    // GET: api/zones/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetZone(int id)
    {
        var zone = await _context.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == id)
            .Select(z => new
            {
                z.ZoneId,
                z.ZoneName,
                z.Location,
                z.Pincode,
                z.Description,
                z.Status,
                z.CreatedAt,
                z.AdminUserId
            })
            .FirstOrDefaultAsync();

        if (zone == null)
        {
            return NotFound(new { message = "Zone not found" });
        }

        return Ok(zone);
    }
}
