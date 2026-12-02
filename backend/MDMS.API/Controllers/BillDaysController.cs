using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class BillDaysController(IBillDayReadService billDayService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetBillDays(CancellationToken cancellationToken)
        => Ok(await billDayService.GetAllAsync(cancellationToken));

    [HttpGet("paged")]
    [ProducesResponseType(typeof(PagedResult<BillDayDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ValidationProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetBillDaysPaged([FromQuery] BillDayPagedQuery query, CancellationToken cancellationToken)
    {
        var result = await billDayService.GetPagedAsync(query, cancellationToken);
        return result.Value is null
            ? NotFound(new { message = result.NotFoundMessage })
            : Ok(result.Value);
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetBillDay(int id, CancellationToken cancellationToken)
    {
        var billDay = await billDayService.GetByIdAsync(id, cancellationToken);
        return billDay is null ? NotFound(new { message = "Bill day not found" }) : Ok(billDay);
    }

    [HttpGet("bill/{billId}")]
    public async Task<IActionResult> GetBillDaysByBill(int billId, CancellationToken cancellationToken)
        => Ok(await billDayService.GetByBillAsync(billId, cancellationToken));
}
