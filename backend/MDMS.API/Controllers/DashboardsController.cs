using System.ComponentModel.DataAnnotations;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/dashboards")]
[ApiController]
public class DashboardsController(IDashboardReadService dashboardService) : ControllerBase
{
    [HttpGet("enterprise")]
    [ProducesResponseType(typeof(EnterpriseDashboardDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<EnterpriseDashboardDto>> GetEnterpriseDashboard(CancellationToken cancellationToken)
        => Ok(await dashboardService.GetEnterpriseDashboardAsync(cancellationToken));

    [HttpGet("zone")]
    [ProducesResponseType(typeof(ZoneDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ZoneDashboardDto>> GetZoneDashboard(
        [FromQuery, Required, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        CancellationToken cancellationToken)
    {
        var dashboard = await dashboardService.GetZoneDashboardAsync(zoneId!.Value, cancellationToken);
        return dashboard is null ? NotFound(new { message = "Zone not found" }) : Ok(dashboard);
    }

    [HttpGet("end-user")]
    [ProducesResponseType(typeof(EndUserDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<EndUserDashboardDto>> GetEndUserDashboard(
        [FromQuery, Required, Range(1, int.MaxValue, ErrorMessage = "userId must be a positive integer.")] int? userId,
        CancellationToken cancellationToken)
    {
        var dashboard = await dashboardService.GetEndUserDashboardAsync(userId!.Value, cancellationToken);
        return dashboard is null ? NotFound(new { message = "Consumer not found" }) : Ok(dashboard);
    }
}
