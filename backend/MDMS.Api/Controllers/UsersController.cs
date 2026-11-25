
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class UsersController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public UsersController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/users
    [HttpGet]
    public async Task<IActionResult> GetUsers()
    {
        var users = await _context.Users
            .AsNoTracking()
            .Select(u => new
            {
                u.UserId,
                u.FullName,
                u.Email,
                u.Phone,
                u.Role,
                u.Status,
                u.ZoneId,
                u.CreatedAt
            })
            .ToListAsync();

        return Ok(users);
    }

    // GET: api/users/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetUser(int id)
    {
        var user = await _context.Users
            .AsNoTracking()
            .Where(u => u.UserId == id)
            .Select(u => new
            {
                u.UserId,
                u.FullName,
                u.Email,
                u.Phone,
                u.Role,
                u.Status,
                u.ZoneId,
                u.CreatedAt
            })
            .FirstOrDefaultAsync();

        if (user == null)
        {
            return NotFound(new { message = "User not found" });
        }

        return Ok(user);
    }

    // GET: api/users/zone/1
    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetUsersByZone(int zoneId)
    {
        var users = await _context.Users
            .AsNoTracking()
            .Where(u => u.ZoneId == zoneId)
            .Select(u => new
            {
                u.UserId,
                u.FullName,
                u.Email,
                u.Phone,
                u.Role,
                u.Status,
                u.ZoneId,
                u.CreatedAt
            })
            .ToListAsync();

        return Ok(users);
    }
}
