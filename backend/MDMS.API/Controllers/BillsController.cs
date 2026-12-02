using MDMS.Application.Interfaces;
using Microsoft.AspNetCore.Mvc;

namespace MDMS.API.Controllers;

[Route("api/[controller]")]
[ApiController]
public class BillsController(IBillReadService billService) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetBills(CancellationToken cancellationToken)
        => Ok(await billService.GetAllAsync(cancellationToken));

    [HttpGet("{id}")]
    public async Task<IActionResult> GetBill(int id, CancellationToken cancellationToken)
    {
        var bill = await billService.GetByIdAsync(id, cancellationToken);
        return bill is null ? NotFound(new { message = "Bill not found" }) : Ok(bill);
    }

    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetBillsByUser(int userId, CancellationToken cancellationToken)
        => Ok(await billService.GetByUserAsync(userId, cancellationToken));
}
