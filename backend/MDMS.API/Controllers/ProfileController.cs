using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public sealed class ProfileController(
    IProfileService profileService,
    INotificationOperationsService notificationOperationsService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetProfile(CancellationToken cancellationToken)
        => this.ToActionResult(await profileService.GetProfileAsync(cancellationToken));

    [HttpPut]
    [ProducesResponseType(typeof(UserProfileDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateProfile(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await profileService.UpdateProfileAsync(request, cancellationToken));

    [HttpPost("change-password")]
    [ProducesResponseType(typeof(ChangePasswordResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> ChangePassword(
        [FromBody] ChangePasswordRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await profileService.ChangePasswordAsync(request, cancellationToken));

    [HttpGet("preferences")]
    [ProducesResponseType(typeof(UserUiPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPreferences(CancellationToken cancellationToken)
        => this.ToActionResult(await notificationOperationsService.GetCurrentUserUiPreferencesAsync(cancellationToken));

    [HttpPut("preferences")]
    [ProducesResponseType(typeof(UserUiPreferencesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdatePreferences(
        [FromBody] UpdateUserUiPreferencesRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await notificationOperationsService.UpdateCurrentUserUiPreferencesAsync(request, cancellationToken));
}
