using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class AlertsController(IAlertReadService alertService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAlerts(CancellationToken cancellationToken)
        => Ok(await alertService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetAlert(int id, CancellationToken cancellationToken)
    {
        var alert = await alertService.GetByIdAsync(id, cancellationToken);
        return alert is null ? NotFound(new { message = "Alert not found" }) : Ok(alert);
    }

    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetAlertsByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await alertService.GetByZoneAsync(zoneId, cancellationToken));
}
