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
public class BillsController(
    IBillReadService billService,
    IDocumentExportService exportService) : ControllerBase
{
    [Authorize(Policy = MdmsPolicies.EnterpriseAdminOnly)]
    [HttpGet]
    [ProducesResponseType(typeof(IReadOnlyList<BillDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBills(CancellationToken cancellationToken)
        => Ok(await billService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<BillListItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBillsPaged([FromQuery] BillPagedQuery query, CancellationToken cancellationToken)
    {
        var result = await billService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(BillDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBill(int id, CancellationToken cancellationToken)
    {
        var bill = await billService.GetByIdAsync(id, cancellationToken);
        return bill is null ? NotFound(new { message = "Bill not found" }) : Ok(bill);
    }

    [HttpGet("{id:int}/details")]
    [ProducesResponseType(typeof(BillDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBillDetails(
        int id,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "userId must be a positive integer.")] int? userId,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        CancellationToken cancellationToken)
    {
        var bill = await billService.GetDetailsAsync(id, userId, zoneId, cancellationToken);
        return bill is null ? NotFound(new { message = "Bill not found" }) : Ok(bill);
    }

    [HttpGet("{id:int}/pdf")]
    [ProducesResponseType(typeof(FileContentResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadBillPdf(
        int id,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "userId must be a positive integer.")] int? userId,
        [FromQuery, Range(1, int.MaxValue, ErrorMessage = "zoneId must be a positive integer.")] int? zoneId,
        CancellationToken cancellationToken)
    {
        var file = await exportService.ExportBillPdfAsync(id, userId, zoneId, cancellationToken);
        return file is null
            ? NotFound(new { message = "Bill not found" })
            : File(file.Content, file.ContentType, file.FileName);
    }

    [HttpGet("user/{userId:int}")]
    [ProducesResponseType(typeof(IReadOnlyList<BillDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetBillsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await billService.GetByUserAsync(userId, cancellationToken));
}
