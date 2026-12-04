using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
public class ZonesController(IZoneReadService zoneService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetZones(CancellationToken cancellationToken)
        => Ok(await zoneService.GetAllAsync(cancellationToken));

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<ZoneListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetZonesPaged([FromQuery] ZonePagedQuery query, CancellationToken cancellationToken)
        => Ok(await zoneService.GetPagedAsync(query, cancellationToken));

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetZone(int id, CancellationToken cancellationToken)
    {
        var zone = await zoneService.GetByIdAsync(id, cancellationToken);
        return zone is null ? NotFound(new { message = "Zone not found" }) : Ok(zone);
    }

    [HttpGet("{id:int}/details")]
    [ProducesResponseType(typeof(ZoneDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetZoneDetails(int id, CancellationToken cancellationToken)
    {
        var zone = await zoneService.GetDetailsAsync(id, cancellationToken);
        return zone is null ? NotFound(new { message = "Zone not found" }) : Ok(zone);
    }
}
