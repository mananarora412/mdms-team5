using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ZoneSettingsController(IZoneSettingReadService settingService, ICorePagedReadService coreReadService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetZoneSettings(CancellationToken cancellationToken)
        => Ok(await settingService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetZoneSetting(int id, CancellationToken cancellationToken)
    {
        var setting = await settingService.GetByIdAsync(id, cancellationToken);
        return setting is null ? NotFound(new { message = "Zone setting not found" }) : Ok(setting);
    }

    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetSettingsByZone(int zoneId, CancellationToken cancellationToken)
    {
        var setting = await settingService.GetByZoneAsync(zoneId, cancellationToken);
        return setting is null ? NotFound(new { message = "Settings not found for this zone" }) : Ok(setting);
    }

    [HttpGet("paged")]
    public async Task<IActionResult> GetPaged([FromQuery] MDMS.Application.DTOs.CorePagedQuery query, CancellationToken ct)
    {
        try { return Ok(await coreReadService.GetZoneSettingsAsync(query, ct)); }
        catch (ArgumentException ex) { ModelState.AddModelError("query", ex.Message); return ValidationProblem(ModelState); }
    }
}
