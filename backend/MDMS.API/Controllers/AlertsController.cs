using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
public class AlertsController(IAlertReadService alertService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    public async Task<IActionResult> GetAlerts(CancellationToken cancellationToken)
        => Ok(await alertService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<AlertListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAlertsPaged([FromQuery] AlertPagedQuery query, CancellationToken cancellationToken)
    {
        var result = await alertService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetAlert(int id, CancellationToken cancellationToken)
    {
        var alert = await alertService.GetByIdAsync(id, cancellationToken);
        return alert is null ? NotFound(new { message = "Alert not found" }) : Ok(alert);
    }

    [HttpGet("zone/{zoneId:int}")]
    public async Task<IActionResult> GetAlertsByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await alertService.GetByZoneAsync(zoneId, cancellationToken));
}
