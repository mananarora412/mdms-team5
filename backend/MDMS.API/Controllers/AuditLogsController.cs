using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
public class AuditLogsController(IAuditLogReadService auditLogService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAuditLogs(CancellationToken cancellationToken)
        => Ok(await auditLogService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<AuditLogListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAuditLogsPaged(
        [FromQuery] AuditLogPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await auditLogService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id:long}")]
    public async Task<IActionResult> GetAuditLog(long id, CancellationToken cancellationToken)
    {
        var log = await auditLogService.GetByIdAsync(id, cancellationToken);
        return log is null ? NotFound(new { message = "Audit log not found" }) : Ok(log);
    }

    [HttpGet("user/{userId:int}")]
    public async Task<IActionResult> GetAuditLogsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await auditLogService.GetByUserAsync(userId, cancellationToken));
}
