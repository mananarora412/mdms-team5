using System.ComponentModel.DataAnnotations;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class UsersController(IUserReadService userService, ICorePagedReadService coreReadService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetUsers(CancellationToken cancellationToken)
        => Ok(await userService.GetAllAsync(cancellationToken));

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

    [HttpGet("zone/{zoneId:int}")]
    public async Task<IActionResult> GetUsersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await userService.GetByZoneAsync(zoneId, cancellationToken));

    [HttpGet("paged")]
    public async Task<IActionResult> GetPaged([FromQuery] MDMS.Application.DTOs.CorePagedQuery query, CancellationToken ct)
        => await CoreQueryResult(async () => await coreReadService.GetUsersAsync(query, ct));

    [HttpGet("{id:int}/details")]
    public async Task<IActionResult> GetDetails(int id, CancellationToken ct)
    {
        var result = await coreReadService.GetUserDetailsAsync(id, ct);
        return result is null ? NotFound(new { message = "User not found" }) : Ok(result);
    }

    [HttpGet("{userId:int}/notification-preferences")]
    public async Task<IActionResult> GetNotificationPreferences(int userId, CancellationToken ct)
    {
        var result = await coreReadService.GetNotificationPreferencesAsync(userId, ct);
        return result is null ? NotFound(new { message = "Notification preferences not found" }) : Ok(result);
    }

    private async Task<IActionResult> CoreQueryResult<T>(Func<Task<T>> query)
    {
        try { return Ok(await query()); }
        catch (ArgumentException ex) { ModelState.AddModelError("query", ex.Message); return ValidationProblem(ModelState); }
    }
}
