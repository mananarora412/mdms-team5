
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class AlertsController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public AlertsController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/alerts
    [HttpGet]
    public async Task<IActionResult> GetAlerts()
    {
        var alerts = await _context.Alerts
            .AsNoTracking()
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.AlertId,
                a.ZoneId,
                a.MeterId,
                a.Title,
                a.Description,
                a.Severity,
                a.Status,
                a.CreatedAt
            })
            .ToListAsync();

        return Ok(alerts);
    }

    // GET: api/alerts/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetAlert(int id)
    {
        var alert = await _context.Alerts
            .AsNoTracking()
            .Where(a => a.AlertId == id)
            .Select(a => new
            {
                a.AlertId,
                a.ZoneId,
                a.MeterId,
                a.Title,
                a.Description,
                a.Severity,
                a.Status,
                a.CreatedAt
            })
            .FirstOrDefaultAsync();

        if (alert == null)
        {
            return NotFound(new { message = "Alert not found" });
        }

        return Ok(alert);
    }

    // GET: api/alerts/zone/1
    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetAlertsByZone(int zoneId)
    {
        var alerts = await _context.Alerts
            .AsNoTracking()
            .Where(a => a.ZoneId == zoneId)
            .OrderByDescending(a => a.CreatedAt)
            .Select(a => new
            {
                a.AlertId,
                a.ZoneId,
                a.MeterId,
                a.Title,
                a.Description,
                a.Severity,
                a.Status,
                a.CreatedAt
            })
            .ToListAsync();

        return Ok(alerts);
    }
}
