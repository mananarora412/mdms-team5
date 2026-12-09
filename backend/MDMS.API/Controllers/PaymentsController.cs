using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api")]
[ApiController]
[Authorize(Policy = MdmsPolicies.ConsumerOnly)]
public sealed class PaymentsController(
    IPaymentService paymentService,
    ICurrentUserService currentUserService) : ControllerBase
{
    [HttpPost("bills/{id:int}/payments/order")]
    [ProducesResponseType(typeof(PaymentOrderResponseDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status502BadGateway)]
    public async Task<IActionResult> CreateOrder(
        int id,
        [FromBody] CreatePaymentOrderRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = currentUserService.GetRequiredUser().UserId;
        var result = await paymentService.CreateOrderAsync(id, actorUserId, request, cancellationToken);
        return Ok(result);
    }

    [HttpPost("bills/{id:int}/payments/mock")]
    [ProducesResponseType(typeof(PaymentResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ExecuteMock(
        int id,
        [FromBody] ExecuteMockPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = currentUserService.GetRequiredUser().UserId;
        var result = await paymentService.ExecuteMockAsync(id, actorUserId, request, cancellationToken);
        return Ok(result);
    }

    [HttpPost("payments/razorpay/verify")]
    [ProducesResponseType(typeof(PaymentResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> VerifyRazorpay(
        [FromBody] VerifyRazorpayPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var actorUserId = currentUserService.GetRequiredUser().UserId;
        var result = await paymentService.VerifyRazorpayAsync(actorUserId, request, cancellationToken);
        return Ok(result);
    }
}
