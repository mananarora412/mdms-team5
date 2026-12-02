
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class BillsController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public BillsController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/bills
    [HttpGet]
    public async Task<IActionResult> GetBills()
    {
        var bills = await _context.Bills
            .AsNoTracking()
            .Select(b => new
            {
                b.BillId,
                b.UserId,
                b.BillingMonth,
                b.TotalAmount,
                b.DueDate,
                b.Status,
                b.PaidOn,
                b.CreatedAt
            })
            .ToListAsync();

        return Ok(bills);
    }

    // GET: api/bills/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetBill(int id)
    {
        var bill = await _context.Bills
            .AsNoTracking()
            .Where(b => b.BillId == id)
            .Select(b => new
            {
                b.BillId,
                b.UserId,
                b.BillingMonth,
                b.TotalAmount,
                b.DueDate,
                b.Status,
                b.PaidOn,
                b.CreatedAt
            })
            .FirstOrDefaultAsync();

        if (bill == null)
        {
            return NotFound(new { message = "Bill not found" });
        }

        return Ok(bill);
    }

    // GET: api/bills/user/1
    [HttpGet("user/{userId}")]
    public async Task<IActionResult> GetBillsByUser(int userId)
    {
        var bills = await _context.Bills
            .AsNoTracking()
            .Where(b => b.UserId == userId)
            .OrderByDescending(b => b.BillingMonth)
            .Select(b => new
            {
                b.BillId,
                b.UserId,
                b.BillingMonth,
                b.TotalAmount,
                b.DueDate,
                b.Status,
                b.PaidOn,
                b.CreatedAt
            })
            .ToListAsync();

        return Ok(bills);
    }
}
