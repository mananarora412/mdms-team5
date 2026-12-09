using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/billing")]
[ApiController]
[Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
public sealed class BillingController(
    IBillingService billingService,
    ICurrentUserService currentUserService,
    IRolePermissionEvaluator rolePermissionEvaluator) : ControllerBase
{
    [HttpPost("generate")]
    [ProducesResponseType(typeof(GenerateBillsResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GenerateMonthlyBills(
        [FromBody] GenerateBillsRequest request,
        CancellationToken cancellationToken)
    {
        var actor = currentUserService.GetRequiredUser();
        await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.BillingGenerate, cancellationToken);
        var actorUserId = actor.UserId;

        try
        {
            var result = await billingService.GenerateMonthlyBillsAsync(request, actorUserId, cancellationToken);
            return Ok(result);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException)
        {
            ModelState.AddModelError(nameof(request.BillingMonth), ex.Message);
            return ValidationProblem(ModelState);
        }
    }
}
