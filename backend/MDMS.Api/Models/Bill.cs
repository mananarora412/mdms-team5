using System;
using System.Collections.Generic;

namespace MDMS.Api.Models;

public partial class Bill
{
    public int BillId { get; set; }

    public int UserId { get; set; }

    public DateOnly BillingMonth { get; set; }

    public decimal TotalAmount { get; set; }

    public DateOnly DueDate { get; set; }

    public string Status { get; set; } = null!;

    public DateOnly? PaidOn { get; set; }

    public DateTime? CreatedAt { get; set; }

    public virtual ICollection<BillDay> BillDays { get; set; } = new List<BillDay>();

    public virtual User User { get; set; } = null!;
}
