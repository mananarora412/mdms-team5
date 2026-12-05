using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
public class ZoneSettingsController(
    IZoneSettingReadService settingService,
    ISettingsWriteService settingsWriteService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneSettingDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetZoneSettings(CancellationToken cancellationToken)
        => Ok(await settingService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<ZoneSettingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetZoneSettingsPaged(
        [FromQuery] ZoneSettingPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await settingService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("details")]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneSettingDetailDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetZoneSettingsDetails(CancellationToken cancellationToken)
        => Ok(await settingService.GetAllDetailsAsync(cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ZoneSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetZoneSetting(int id, CancellationToken cancellationToken)
    {
        var setting = await settingService.GetByIdAsync(id, cancellationToken);
        return setting is null ? NotFound(new { message = "Zone setting not found" }) : Ok(setting);
    }

    [HttpGet("zone/{zoneId:int}")]
    [ProducesResponseType(typeof(ZoneSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSettingsByZone(int zoneId, CancellationToken cancellationToken)
    {
        var setting = await settingService.GetByZoneAsync(zoneId, cancellationToken);
        return setting is null ? NotFound(new { message = "Settings not found for this zone" }) : Ok(setting);
    }

    [HttpGet("zone/{zoneId:int}/details")]
    [ProducesResponseType(typeof(ZoneSettingDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetSettingsDetailsByZone(int zoneId, CancellationToken cancellationToken)
    {
        var setting = await settingService.GetDetailsByZoneAsync(zoneId, cancellationToken);
        return setting is null ? NotFound(new { message = "Settings not found for this zone" }) : Ok(setting);
    }

    [HttpPut("zone/{zoneId:int}")]
    [ProducesResponseType(typeof(ZoneSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateZoneSetting(
        int zoneId,
        [FromBody] UpdateZoneSettingRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await settingsWriteService.UpdateZoneSettingAsync(zoneId, request, cancellationToken));
}
