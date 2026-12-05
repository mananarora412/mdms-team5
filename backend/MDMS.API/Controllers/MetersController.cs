using System.ComponentModel.DataAnnotations;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public class MetersController(
    IMeterReadService meterService,
    IMeterWriteService meterWriteService,
    IMeterExportAndBulkService meterExportAndBulkService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<MeterDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMeters(CancellationToken cancellationToken)
        => Ok(await meterService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<MeterListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMetersPaged([FromQuery] MeterPagedQuery query, CancellationToken cancellationToken)
    {
        var result = await meterService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("export")]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportMetersCsv(
        [FromQuery] MeterPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await meterExportAndBulkService.ExportMetersCsvAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : File(result.Value, "text/csv; charset=utf-8", "meters-export.csv");
    }

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPost("bulk-deactivate")]
    [ProducesResponseType(typeof(BulkMeterDeactivationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> BulkDeactivateMeters(
        [FromBody] BulkDeactivateMetersRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await meterExportAndBulkService.BulkDeactivateAsync(request, cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(MeterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMeter(int id, CancellationToken cancellationToken)
    {
        var meter = await meterService.GetByIdAsync(id, cancellationToken);
        return meter is null ? NotFound(new { message = "Meter not found" }) : Ok(meter);
    }

    [HttpGet("{id:int}/details")]
    [ProducesResponseType(typeof(MeterDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetMeterDetails(
        int id,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "userId must be a positive integer.")] int? userId,
        CancellationToken cancellationToken)
    {
        var meter = await meterService.GetDetailsAsync(id, zoneId, userId, cancellationToken);
        return meter is null ? NotFound(new { message = "Meter not found" }) : Ok(meter);
    }

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpGet("zone/{zoneId:int}")]
    [ProducesResponseType(typeof(IReadOnlyList<MeterDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMetersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await meterService.GetByZoneAsync(zoneId, cancellationToken));

    [HttpGet("user/{userId:int}")]
    [ProducesResponseType(typeof(IReadOnlyList<MeterDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetMetersByUser(int userId, CancellationToken cancellationToken)
        => Ok(await meterService.GetByUserAsync(userId, cancellationToken));

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPost]
    [ProducesResponseType(typeof(MeterDto), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateMeter(
        [FromBody] CreateMeterRequest request,
        CancellationToken cancellationToken)
    {
        var result = await meterWriteService.CreateAsync(request, cancellationToken);
        return this.ToCreatedResult(
            result,
            nameof(GetMeter),
            result.Value is null ? null : new { id = result.Value.MeterId });
    }

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(MeterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateMeter(
        int id,
        [FromBody] UpdateMeterRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await meterWriteService.UpdateAsync(id, request, cancellationToken));

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(typeof(MeterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateMeterStatus(
        int id,
        [FromBody] UpdateMeterStatusRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await meterWriteService.UpdateStatusAsync(id, request, cancellationToken));
}
