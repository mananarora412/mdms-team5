using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
public class AuditLogsController(
    IAuditLogReadService auditLogService,
    IDocumentExportService exportService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<AuditLogDto>), StatusCodes.Status200OK)]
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

    [HttpGet("export")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] AuditLogPagedQuery query,
        [FromQuery] string? format,
        CancellationToken cancellationToken)
    {
        var effectiveFormat = string.IsNullOrWhiteSpace(format) ? "csv" : format.Trim().ToLowerInvariant();
        if (effectiveFormat is not ("csv" or "pdf"))
        {
            ModelState.AddModelError(nameof(format), "format must be one of: csv, pdf.");
            return ValidationProblem(ModelState);
        }

        var result = await exportService.ExportAuditLogsAsync(query, effectiveFormat, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }

    [HttpGet("{id:long}")]
    [ProducesResponseType(typeof(AuditLogDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetAuditLog(long id, CancellationToken cancellationToken)
    {
        var log = await auditLogService.GetByIdAsync(id, cancellationToken);
        return log is null ? NotFound(new { message = "Audit log not found" }) : Ok(log);
    }

    [HttpGet("user/{userId:int}")]
    [ProducesResponseType(typeof(IReadOnlyList<AuditLogDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetAuditLogsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await auditLogService.GetByUserAsync(userId, cancellationToken));
}
