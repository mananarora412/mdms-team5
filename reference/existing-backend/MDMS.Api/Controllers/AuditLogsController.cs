
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class AuditLogsController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public AuditLogsController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/auditlogs
    [HttpGet]
    public async Task<IActionResult> GetAuditLogs()
    {
        var logs = await _context.AuditLogs
            .AsNoTracking()
            .OrderByDescending(a => a.Timestamp)
            .Select(a => new
            {
                a.LogId,
                a.UserId,
                a.Action,
                a.Resource,
                a.Status,
                a.Timestamp
            })
            .ToListAsync();

        return Ok(logs);
    }

    // GET: api/auditlogs/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetAuditLog(long id)
    {
        var log = await _context.AuditLogs
            .AsNoTracking()
            .Where(a => a.LogId == id)
            .Select(a => new
            {
                a.LogId,
                a.UserId,
                a.Action,
                a.Resource,
                a.Status,
                a.Timestamp
            })
            .FirstOrDefaultAsync();

        if (log == null)
        {
            return NotFound(new { message = "Audit log not found" });
        }

        return Ok(log);
    }

    // GET: api/auditlogs/user/1
    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetAuditLogsByUser(int userId)
    {
        var logs = await _context.AuditLogs
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .OrderByDescending(a => a.Timestamp)
            .Select(a => new
            {
                a.LogId,
                a.UserId,
                a.Action,
                a.Resource,
                a.Status,
                a.Timestamp
            })
            .ToListAsync();

        return Ok(logs);
    }
}
