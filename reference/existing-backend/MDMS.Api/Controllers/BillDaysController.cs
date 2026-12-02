
using MDMS.Api.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Api.Controllers;

[Route("api/[controller]")]
[ApiController]
public class BillDaysController : ControllerBase
{
    private readonly MdmsDbContext _context;

    public BillDaysController(MdmsDbContext context)
    {
        _context = context;
    }

    // GET: api/billdays
    [HttpGet]
    public async Task<IActionResult> GetBillDays()
    {
        var billDays = await _context.BillDays
            .AsNoTracking()
            .Select(b => new
            {
                b.BillDayId,
                b.BillId,
                b.ReadingDate,
                b.MeterReading,
                b.Consumption,
                b.Cost
            })
            .ToListAsync();

        return Ok(billDays);
    }

    // GET: api/billdays/1
    [HttpGet("{id}")]
    public async Task<IActionResult> GetBillDay(int id)
    {
        var billDay = await _context.BillDays
            .AsNoTracking()
            .Where(b => b.BillDayId == id)
            .Select(b => new
            {
                b.BillDayId,
                b.BillId,
                b.ReadingDate,
                b.MeterReading,
                b.Consumption,
                b.Cost
            })
            .FirstOrDefaultAsync();

        if (billDay == null)
        {
            return NotFound(new { message = "Bill day not found" });
        }

        return Ok(billDay);
    }

    // GET: api/billdays/bill/1
    [HttpGet("bill/{billId}")]
    public async Task<IActionResult> GetBillDaysByBill(int billId)
    {
        var billDays = await _context.BillDays
            .AsNoTracking()
            .Where(b => b.BillId == billId)
            .OrderBy(b => b.ReadingDate)
            .Select(b => new
            {
                b.BillDayId,
                b.BillId,
                b.ReadingDate,
                b.MeterReading,
                b.Consumption,
                b.Cost
            })
            .ToListAsync();

        return Ok(billDays);
    }
}
