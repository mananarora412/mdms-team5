using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public sealed class PaymentsController(
    IPaymentService paymentService,
    IPaymentReadService paymentReadService,
    IDocumentExportService documentExportService,
    ICurrentUserService currentUserService,
    IRolePermissionEvaluator rolePermissionEvaluator) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.ConsumerOnly)]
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
        var actor = currentUserService.GetRequiredUser();
        await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.PaymentsPay, cancellationToken);
        var result = await paymentService.CreateOrderAsync(id, actor.UserId, request, cancellationToken);
        return Ok(result);
    }

    [Authorize(Policy = MdmsPolicies.ConsumerOnly)]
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
        var actor = currentUserService.GetRequiredUser();
        await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.PaymentsPay, cancellationToken);
        var result = await paymentService.ExecuteMockAsync(id, actor.UserId, request, cancellationToken);
        return Ok(result);
    }

    [Authorize(Policy = MdmsPolicies.ConsumerOnly)]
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
        var actor = currentUserService.GetRequiredUser();
        await rolePermissionEvaluator.EnsureGrantedAsync(actor, RolePermissionKeys.PaymentsPay, cancellationToken);
        var result = await paymentService.VerifyRazorpayAsync(actor.UserId, request, cancellationToken);
        return Ok(result);
    }

    [HttpGet("payments/paged")]
    [ProducesResponseType(typeof(PagedResult<PaymentTransactionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPaymentsPaged(
        [FromQuery] PaymentPagedQuery query,
        CancellationToken cancellationToken)
    {
        var result = await paymentReadService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("payments/{id:long}/receipt/metadata")]
    [ProducesResponseType(typeof(PaymentReceiptMetadataDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> GetPaymentReceiptMetadata(
        long id,
        CancellationToken cancellationToken)
        => this.ToActionResult(await paymentReadService.GetReceiptMetadataAsync(id, cancellationToken));

    [HttpGet("payments/{id:long}/receipt")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DownloadPaymentReceiptPdf(
        long id,
        CancellationToken cancellationToken)
    {
        var result = await documentExportService.ExportPaymentReceiptPdfAsync(id, cancellationToken);
        if (!result.Succeeded || result.Value is null)
        {
            return this.ToProblemResult(result.Error!);
        }

        return File(result.Value.Content, result.Value.ContentType, result.Value.FileName);
    }
}
