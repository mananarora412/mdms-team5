using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class ZonesController(IZoneReadService zoneService, ICorePagedReadService coreReadService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetZones(CancellationToken cancellationToken)
        => Ok(await zoneService.GetAllAsync(cancellationToken));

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
    [HttpGet("paged")]
    public async Task<IActionResult> GetPaged([FromQuery] MDMS.Application.DTOs.CorePagedQuery query, CancellationToken ct)
        => await CoreQueryResult(async () => await coreReadService.GetZonesAsync(query, ct));

    [HttpGet("{id:int}/details")]
    public async Task<IActionResult> GetDetails(int id, CancellationToken ct)
    {
        var result = await coreReadService.GetZoneDetailsAsync(id, ct);
        return result is null ? NotFound(new { message = "Zone not found" }) : Ok(result);
    }

    private async Task<IActionResult> CoreQueryResult<T>(Func<Task<T>> query)
    {
        try { return Ok(await query()); }
        catch (ArgumentException ex) { ModelState.AddModelError("query", ex.Message); return ValidationProblem(ModelState); }
    }
}
