using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class BillDaysController(IBillDayReadService billDayService, ICorePagedReadService coreReadService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetBillDays(CancellationToken cancellationToken)
        => Ok(await billDayService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetBillDay(int id, CancellationToken cancellationToken)
    {
        var billDay = await billDayService.GetByIdAsync(id, cancellationToken);
        return billDay is null ? NotFound(new { message = "Bill day not found" }) : Ok(billDay);
    }

    [HttpGet("bill/{billId}")]
    public async Task<IActionResult> GetBillDaysByBill(int billId, CancellationToken cancellationToken)
        => Ok(await billDayService.GetByBillAsync(billId, cancellationToken));

    [HttpGet("paged")]
    public async Task<IActionResult> GetPaged([FromQuery] MDMS.Application.DTOs.CorePagedQuery query, CancellationToken ct)
    {
        try { return Ok(await coreReadService.GetBillDaysAsync(query, ct)); }
        catch (ArgumentException ex) { ModelState.AddModelError("query", ex.Message); return ValidationProblem(ModelState); }
    }
}
