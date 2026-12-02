using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class UsersController(IUserReadService userService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetUsers(CancellationToken cancellationToken)
        => Ok(await userService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetUser(int id, CancellationToken cancellationToken)
    {
        var user = await userService.GetByIdAsync(id, cancellationToken);
        return user is null ? NotFound(new { message = "User not found" }) : Ok(user);
    }

    [HttpGet("zone/{zoneId}")]
    public async Task<IActionResult> GetUsersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await userService.GetByZoneAsync(zoneId, cancellationToken));
}
