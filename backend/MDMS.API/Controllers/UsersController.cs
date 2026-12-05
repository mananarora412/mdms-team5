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
public class UsersController(
    IUserReadService userService,
    IUserWriteService userWriteService,
    INotificationOperationsService notificationOperationsService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<UserDto>), StatusCodes.Status200OK)]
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
    [ProducesResponseType(typeof(UserDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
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

    [HttpPut("{userId:int}/notification-preferences")]
    [ProducesResponseType(typeof(UserNotificationPreferenceDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateNotificationPreferences(
        [Range(1, int.MaxValue, ErrorMessage = "userId must be a positive integer.")] int userId,
        [FromBody] UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await notificationOperationsService.UpdatePreferencesAsync(userId, request, cancellationToken));

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpGet("zone/{zoneId:int}")]
    [ProducesResponseType(typeof(IReadOnlyList<UserDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetUsersByZone(int zoneId, CancellationToken cancellationToken)
        => Ok(await userService.GetByZoneAsync(zoneId, cancellationToken));

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPost]
    [ProducesResponseType(typeof(UserMutationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateUser(
        [FromBody] CreateUserRequest request,
        CancellationToken cancellationToken)
    {
        var result = await userWriteService.CreateAsync(request, cancellationToken);
        return this.ToCreatedResult(
            result,
            nameof(GetUser),
            result.Value is null ? null : new { id = result.Value.User.UserId });
    }

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(UserMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateUser(
        int id,
        [FromBody] UpdateUserRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await userWriteService.UpdateAsync(id, request, cancellationToken));

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPatch("{id:int}/status")]
    [ProducesResponseType(typeof(UserMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateUserStatus(
        int id,
        [FromBody] UpdateUserStatusRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await userWriteService.UpdateStatusAsync(id, request, cancellationToken));

    [Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
    [HttpPost("{id:int}/resend-setup")]
    [ProducesResponseType(typeof(UserMutationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ResendSetupLink(
        int id,
        [FromBody] ResendSetupRequest? request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await userWriteService.ResendSetupLinkAsync(id, request, cancellationToken));
}
