
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class EnterpriseSettingsController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public EnterpriseSettingsController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/enterprisesettings
    [HttpGet]
    public async Task<IActionResult> GetEnterpriseSettings()
    {
        var settings = await _context.EnterpriseSettings
            .AsNoTracking()
            .Select(s => new
            {
                s.SettingId,
                s.DataRetentionPeriod,
                s.AutoLogoutTimer,
                s.AuditLogRetention,
                s.TimeZone,
                s.DefaultLanguage,
                s.Currency,
                s.EmailNotifications,
                s.Smsnotifications
            })
            .ToListAsync();

        return Ok(settings);
    }

    // GET: api/enterprisesettings/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetEnterpriseSetting(int id)
    {
        var setting = await _context.EnterpriseSettings
            .AsNoTracking()
            .Where(s => s.SettingId == id)
            .Select(s => new
            {
                s.SettingId,
                s.DataRetentionPeriod,
                s.AutoLogoutTimer,
                s.AuditLogRetention,
                s.TimeZone,
                s.DefaultLanguage,
                s.Currency,
                s.EmailNotifications,
                s.Smsnotifications
            })
            .FirstOrDefaultAsync();

        if (setting == null)
        {
            return NotFound(new { message = "Enterprise settings not found" });
        }

        return Ok(setting);
    }
}
