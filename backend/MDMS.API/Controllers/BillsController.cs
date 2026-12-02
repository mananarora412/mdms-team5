using System.ComponentModel.DataAnnotations;
using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class BillsController(IBillReadService billService, ICorePagedReadService coreReadService) : ControllerBase
{
    [HttpGet]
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

    [HttpGet("user/{userId:int}")]
    public async Task<IActionResult> GetBillsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await billService.GetByUserAsync(userId, cancellationToken));

    [HttpGet("paged")]
    public async Task<IActionResult> GetPaged([FromQuery] MDMS.Application.DTOs.CorePagedQuery query, CancellationToken ct)
        => await CoreQueryResult(async () => await coreReadService.GetBillsAsync(query, ct));

    [HttpGet("{id:int}/details")]
    public async Task<IActionResult> GetDetails(int id, CancellationToken ct)
    {
        var bill = await coreReadService.GetBillDetailsAsync(id, ct);
        return bill is null ? NotFound(new { message = "Bill not found" }) : Ok(bill);
    }

    private async Task<IActionResult> CoreQueryResult<T>(Func<Task<T>> query)
    {
        try { return Ok(await query()); }
        catch (ArgumentException ex) { ModelState.AddModelError("query", ex.Message); return ValidationProblem(ModelState); }
    }
}
