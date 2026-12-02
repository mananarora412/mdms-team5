using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class AuditLogsController(IAuditLogReadService auditLogService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAuditLogs(CancellationToken cancellationToken)
        => Ok(await auditLogService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetAuditLog(long id, CancellationToken cancellationToken)
    {
        var log = await auditLogService.GetByIdAsync(id, cancellationToken);
        return log is null ? NotFound(new { message = "Audit log not found" }) : Ok(log);
    }

    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetAuditLogsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await auditLogService.GetByUserAsync(userId, cancellationToken));
}
