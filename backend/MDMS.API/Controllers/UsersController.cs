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
public class UsersController(IUserReadService userService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    public async Task<IActionResult> GetUsers(CancellationToken cancellationToken)
        => Ok(await userService.GetAllAsync(cancellationToken));

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<UserListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUsersPaged([FromQuery] UserPagedQuery query, CancellationToken cancellationToken)
    {
        var result = await userService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> GetUser(int id, CancellationToken cancellationToken)
    {
        var user = await userService.GetByIdAsync(id, cancellationToken);
        return user is null ? NotFound(new { message = "User not found" }) : Ok(user);
    }

    [HttpGet("{id:int}/details")]
    [ProducesResponseType(typeof(UserDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetUserDetails(int id, CancellationToken cancellationToken)
    {
        var user = await userService.GetDetailsAsync(id, cancellationToken);
        return user is null ? NotFound(new { message = "User not found" }) : Ok(user);
    }

    [HttpGet("{userId:int}/notification-preferences")]
    [ProducesResponseType(typeof(UserNotificationPreferenceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetNotificationPreferences(
        [Range(1, int.MaxValue, ErrorMessage = "userId must be a positive integer.")] int userId,
        CancellationToken cancellationToken)
    {
        var result = await userService.GetNotificationPreferencesAsync(userId, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpGet("zone/{zoneId:int}")]
    public async Task<IActionResult> GetUsersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await userService.GetByZoneAsync(zoneId, cancellationToken));
}
