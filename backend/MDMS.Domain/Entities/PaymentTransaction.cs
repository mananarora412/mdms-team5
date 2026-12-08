namespace MDMS.Domain.Entities;

public partial class PaymentTransaction
{
    public long PaymentTransactionId { get; set; }

    public int BillId { get; set; }

    public int UserId { get; set; }

    public string Provider { get; set; } = null!;

    public string? PaymentMethod { get; set; }

    public decimal Amount { get; set; }

    public long AmountMinorUnits { get; set; }

    public decimal ReservedAmount { get; set; }

    public string Currency { get; set; } = "INR";

    public string Status { get; set; } = null!;

    public string IdempotencyKey { get; set; } = null!;

    public string? GatewayOrderId { get; set; }

    public string? GatewayPaymentId { get; set; }

    public string? GatewaySignature { get; set; }

    public string? ReceiptNumber { get; set; }

    public string? FailureCode { get; set; }

    public string? FailureReason { get; set; }

    public string? ReconciliationNote { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public DateTime? VerifiedAtUtc { get; set; }

    public DateTime? CompletedAtUtc { get; set; }

    public DateTime? ExpiresAtUtc { get; set; }

    public Guid ConcurrencyStamp { get; set; } = Guid.NewGuid();

    public virtual Bill Bill { get; set; } = null!;

    public virtual User User { get; set; } = null!;
}
