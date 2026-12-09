using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class AlertsController(
    IAlertReadService alertService,
    IAlertWriteService alertWriteService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AlertDto>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAlert(int id, CancellationToken cancellationToken)
    {
        var alert = await alertService.GetByIdAsync(id, cancellationToken);
        return alert is null ? NotFound(new { message = "Alert not found" }) : Ok(alert);
    }

    [HttpGet("zone/{zoneId:int}")]
    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [ProducesResponseType(typeof(IReadOnlyList<AlertDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAlertsByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await alertService.GetByZoneAsync(zoneId, cancellationToken));

    [HttpPatch("{id:int}/acknowledge")]
    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> AcknowledgeAlert(
        int id,
        [FromBody] UpdateAlertStatusRequest? request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await alertWriteService.UpdateStatusAsync(
            id,
            new UpdateAlertStatusRequest("Acknowledged", request?.Notes),
            cancellationToken));

    [HttpPatch("{id:int}/resolve")]
    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResolveAlert(
        int id,
        [FromBody] UpdateAlertStatusRequest? request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await alertWriteService.UpdateStatusAsync(
            id,
            new UpdateAlertStatusRequest("Resolved", request?.Notes),
            cancellationToken));

    [HttpPatch("{id:int}/status")]
    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [ProducesResponseType(typeof(AlertDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateAlertStatus(
        int id,
        [FromBody] UpdateAlertStatusRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await alertWriteService.UpdateStatusAsync(id, request, cancellationToken));
}
