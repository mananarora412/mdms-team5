using System;
using System.Collections.Generic;

namespace MDMS.Api.Models;

public partial class MeterReading
{
    public long ReadingId { get; set; }

    public int MeterId { get; set; }

    public DateTime ReadingTime { get; set; }

    public decimal ReadingValue { get; set; }

    public decimal? Consumption { get; set; }

    public virtual Meter Meter { get; set; } = null!;
}
