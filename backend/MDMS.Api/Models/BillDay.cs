using System;
using System.Collections.Generic;

namespace MDMS.Api.Models;

public partial class BillDay
{
    public int BillDayId { get; set; }

    public int BillId { get; set; }

    public DateOnly ReadingDate { get; set; }

    public decimal MeterReading { get; set; }

    public decimal Consumption { get; set; }

    public decimal Cost { get; set; }

    public virtual Bill Bill { get; set; } = null!;
}
