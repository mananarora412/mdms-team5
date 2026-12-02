using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ZonesController(IZoneReadService zoneService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetZones(CancellationToken cancellationToken)
        => Ok(await zoneService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetZone(int id, CancellationToken cancellationToken)
    {
        var zone = await zoneService.GetByIdAsync(id, cancellationToken);
        return zone is null ? NotFound(new { message = "Zone not found" }) : Ok(zone);
    }
}
