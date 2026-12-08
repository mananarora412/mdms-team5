using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/meter-commands")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
public class MeterCommandsController(IMeterCommandService meterCommandService) : ControllerBase
{
    [HttpPost("bulk")]
    [ProducesResponseType(typeof(BulkCommandSubmissionResponse), StatusCodes.Status202Accepted)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> SubmitBulkCommand(
        [FromBody] SubmitBulkCommandRequest request,
        CancellationToken cancellationToken)
    {
        var result = await meterCommandService.SubmitBulkAsync(request, cancellationToken);
        if (!result.Succeeded)
        {
            return this.ToProblemResult(result.Error!);
        }

        return AcceptedAtAction(
            nameof(GetRequestSummary),
            new { requestId = result.Value!.RequestId },
            result.Value);
    }

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<BulkCommandRequestDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedRequests(
        [FromQuery] BulkCommandPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await meterCommandService.GetPagedRequestsAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{requestId:long}")]
    [ProducesResponseType(typeof(BulkCommandSummaryDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRequestSummary(
        long requestId,
        CancellationToken cancellationToken)
    {
        var result = await meterCommandService.GetRequestSummaryAsync(requestId, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{requestId:long}/commands")]
    [ProducesResponseType(typeof(PagedResult<MeterCommandDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPagedCommands(
        long requestId,
        [FromQuery] MeterCommandPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await meterCommandService.GetPagedCommandsAsync(requestId, query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }
}
