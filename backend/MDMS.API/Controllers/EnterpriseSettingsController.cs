using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
public class EnterpriseSettingsController(
    IEnterpriseSettingReadService settingService,
    ISettingsWriteService settingsWriteService,
    IRolePermissionManagementService rolePermissionService) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<EnterpriseSettingDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetEnterpriseSettings(CancellationToken cancellationToken)
        => Ok(await settingService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<EnterpriseSettingDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetEnterpriseSettingsPaged(
        [FromQuery] EnterpriseSettingPagedQuery query,
        CancellationToken cancellationToken)
        => Ok(await settingService.GetPagedAsync(query, cancellationToken));

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(EnterpriseSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetEnterpriseSetting(int id, CancellationToken cancellationToken)
    {
        var setting = await settingService.GetByIdAsync(id, cancellationToken);
        return setting is null ? NotFound(new { message = "Enterprise settings not found" }) : Ok(setting);
    }

    [HttpGet("current")]
    [ProducesResponseType(typeof(EnterpriseSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetCurrentEnterpriseSetting(CancellationToken cancellationToken)
    {
        var setting = await settingsWriteService.GetCurrentEnterpriseSettingAsync(cancellationToken);
        return setting is null ? NotFound(new { message = "Enterprise settings not found" }) : Ok(setting);
    }

    [HttpPut]
    [HttpPut("current")]
    [ProducesResponseType(typeof(EnterpriseSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> UpdateCurrentEnterpriseSetting(
        [FromBody] UpdateEnterpriseSettingRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await settingsWriteService.UpdateEnterpriseSettingAsync(null, request, cancellationToken));

    [HttpPut("{id:int}")]
    [ProducesResponseType(typeof(EnterpriseSettingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> UpdateEnterpriseSetting(
        int id,
        [FromBody] UpdateEnterpriseSettingRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await settingsWriteService.UpdateEnterpriseSettingAsync(id, request, cancellationToken));

    [HttpGet("permissions")]
    [ProducesResponseType(typeof(RolePermissionMatrixDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetRolePermissions(CancellationToken cancellationToken)
        => Ok(await rolePermissionService.GetMatrixAsync(cancellationToken));

    [HttpPut("permissions")]
    [ProducesResponseType(typeof(RolePermissionMatrixDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> UpdateRolePermissions(
        [FromBody] UpdateRolePermissionsRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await rolePermissionService.UpdateMatrixAsync(request, cancellationToken));
}
