namespace MDMS.Domain.Entities;

public partial class Bill
{
    public int BillId { get; set; }

    public int MeterId { get; set; }

    public int UserId { get; set; }

    public DateOnly BillingMonth { get; set; }

    public DateOnly BillingPeriodStart { get; set; }

    public DateOnly BillingPeriodEnd { get; set; }

    public decimal TotalConsumption { get; set; }

    public string TariffMode { get; set; } = "Slab";

    public string TariffSnapshotJson { get; set; } = "{}";

    public decimal EnergyCharge { get; set; }

    public decimal FixedCharge { get; set; }

    public decimal TaxAmount { get; set; }

    public decimal LateFee { get; set; }

    public decimal TotalAmount { get; set; }

    public string Currency { get; set; } = "INR";

    public DateOnly DueDate { get; set; }

    public string Status { get; set; } = null!;

    public DateOnly? PaidOn { get; set; }

    public DateTime? CreatedAt { get; set; }

    public DateTime GeneratedAtUtc { get; set; }

    public DateTime? LateFeeAppliedAtUtc { get; set; }

    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();

    public virtual ICollection<BillDay> BillDays { get; set; } = new List<BillDay>();

    public virtual Meter Meter { get; set; } = null!;

    public virtual ICollection<PaymentTransaction> PaymentTransactions { get; set; } = new List<PaymentTransaction>();

    public virtual User User { get; set; } = null!;
}
