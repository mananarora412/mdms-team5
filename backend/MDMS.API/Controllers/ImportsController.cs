using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize(Policy = MdmsPolicies.AdminOrZoneAdmin)]
public sealed class ImportsController(ICsvImportService csvImportService) : ControllerBase
{
    [HttpGet("customers/template")]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public IActionResult DownloadCustomerTemplate()
        => File(csvImportService.GetCustomerTemplateCsv(), "text/csv; charset=utf-8", "customer-import-template.csv");

    [HttpGet("meters/template")]
    [Produces("text/csv")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    public IActionResult DownloadMeterTemplate()
        => File(csvImportService.GetMeterTemplateCsv(), "text/csv; charset=utf-8", "meter-import-template.csv");

    [HttpPost("customers/preview")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    [ProducesResponseType(typeof(CustomerImportPreviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> PreviewCustomers(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return this.ToActionResult(MutationResult<CustomerImportPreviewResponse>.ValidationError(
                "File",
                "CSV file is required."));
        }

        await using var stream = file.OpenReadStream();
        var result = await csvImportService.PreviewCustomersCsvAsync(
            stream,
            file.FileName,
            file.ContentType,
            file.Length,
            cancellationToken);
        return this.ToActionResult(result);
    }

    [HttpPost("customers/confirm")]
    [ProducesResponseType(typeof(ConfirmCustomerImportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmCustomers(
        [FromBody] ConfirmCustomerImportRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await csvImportService.ConfirmCustomersImportAsync(request, cancellationToken));

    [HttpPost("meters/preview")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(2 * 1024 * 1024)]
    [ProducesResponseType(typeof(MeterImportPreviewResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> PreviewMeters(
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null)
        {
            return this.ToActionResult(MutationResult<MeterImportPreviewResponse>.ValidationError(
                "File",
                "CSV file is required."));
        }

        await using var stream = file.OpenReadStream();
        var result = await csvImportService.PreviewMetersCsvAsync(
            stream,
            file.FileName,
            file.ContentType,
            file.Length,
            cancellationToken);
        return this.ToActionResult(result);
    }

    [HttpPost("meters/confirm")]
    [ProducesResponseType(typeof(ConfirmMeterImportResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> ConfirmMeters(
        [FromBody] ConfirmMeterImportRequest request,
        CancellationToken cancellationToken)
        => this.ToActionResult(await csvImportService.ConfirmMetersImportAsync(request, cancellationToken));
}
