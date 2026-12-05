using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
public class ZonesController(
    IZoneReadService zoneService,
    IZoneWriteService zoneWriteService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<ZoneDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetZones(CancellationToken cancellationToken)
        => Ok(await zoneService.GetAllAsync(cancellationToken));

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<ZoneListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetZonesPaged([FromQuery] ZonePagedQuery query, CancellationToken cancellationToken)
        => Ok(await zoneService.GetPagedAsync(query, cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(ZoneDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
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

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpPost]
    [ProducesResponseType(typeof(ZoneMutationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateZone(
        [FromBody] CreateZoneRequest request,
        CancellationToken cancellationToken)
    {
        var result = await zoneWriteService.CreateAsync(request, cancellationToken);
        return this.ToCreatedResult(
            result,
            nameof(GetZone),
            result.Value is null ? null : new { id = result.Value.Zone.ZoneId });
    }

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(ZoneMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateZone(
        int id,
        [FromBody] UpdateZoneRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await zoneWriteService.UpdateAsync(id, request, cancellationToken));

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet("{id:int}/deactivation-impact")]
    [ProducesResponseType(typeof(ZoneDeactivationImpactDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetDeactivationImpact(
        int id,
        CancellationToken cancellationToken)
        => this.ToActionResult(await zoneWriteService.GetDeactivationImpactAsync(id, cancellationToken));

    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(typeof(ZoneMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateZoneStatus(
        int id,
        [FromBody] UpdateZoneStatusRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await zoneWriteService.UpdateStatusAsync(id, request, cancellationToken));
}
