using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

public sealed record TariffConfigSnapshot(
    TariffMode Mode,
    decimal Slab1Rate,
    decimal Slab2Rate,
    decimal Slab3Rate,
    decimal FixedCharge,
    decimal TaxRate,
    decimal LateFee,
    decimal FixedTariffRatePerKwh);

public sealed record TariffCalculationResult(
    TariffMode Mode,
    decimal Units,
    decimal EnergyCharge,
    decimal FixedCharge,
    decimal TaxAmount,
    decimal TotalAmount);

public sealed record GenerateBillsRequest(
    [Required]
    [RegularExpression(@"^\d{4}-\d{2}$", ErrorMessage = "BillingMonth must be in yyyy-MM format.")]
    string BillingMonth,
    IReadOnlyList<int>? MeterIds = null,
    bool DryRun = false);

public sealed record GenerateBillsSkippedItem(
    int MeterId,
    string MeterNumber,
    string Reason);

public sealed record GenerateBillsResponse(
    string BillingMonth,
    string TariffMode,
    bool DryRun,
    int GeneratedCount,
    int SkippedCount,
    IReadOnlyList<GenerateBillsSkippedItem> SkippedItems);

public sealed record Phase3BillDetailDto(
    int BillId,
    int MeterId,
    string MeterNumber,
    int UserId,
    string CustomerName,
    DateOnly BillingMonth,
    DateOnly BillingPeriodStart,
    DateOnly BillingPeriodEnd,
    decimal TotalConsumption,
    string TariffMode,
    decimal EnergyCharge,
    decimal FixedCharge,
    decimal TaxAmount,
    decimal LateFee,
    decimal TotalAmount,
    string Currency,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    DateTime GeneratedAtUtc,
    DateTime? LateFeeAppliedAtUtc,
    IReadOnlyList<BillDayDto> Days);

public sealed record CreatePaymentOrderRequest(
    [Required] string Provider,
    [Required] string PaymentMethod,
    [Required, StringLength(100, MinimumLength = 8)] string IdempotencyKey);

public sealed record PaymentOrderResponseDto(
    long PaymentTransactionId,
    int BillId,
    string Provider,
    string Status,
    string GatewayOrderId,
    decimal ReservedAmount,
    long AmountMinorUnits,
    string Currency,
    DateTime? ExpiresAtUtc,
    string? RazorpayKeyId);

public sealed record ExecuteMockPaymentRequest(
    [Range(1, long.MaxValue)] long PaymentTransactionId,
    [Required] string PaymentMethod,
    string? SimulateOutcome = null);

public sealed record VerifyRazorpayPaymentRequest(
    [Range(1, long.MaxValue)] long PaymentTransactionId,
    [Required] string RazorpayOrderId,
    [Required] string RazorpayPaymentId,
    [Required] string RazorpaySignature);

public sealed record PaymentResultDto(
    long PaymentTransactionId,
    int BillId,
    string Provider,
    string? PaymentMethod,
    decimal Amount,
    string Currency,
    string Status,
    string? GatewayOrderId,
    string? GatewayPaymentId,
    string? ReceiptNumber,
    string? FailureCode,
    string? FailureReason,
    DateTime CreatedAtUtc,
    DateTime? VerifiedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record PaymentTransactionDto(
    long PaymentTransactionId,
    int BillId,
    int MeterId,
    string MeterNumber,
    DateOnly BillingMonth,
    int UserId,
    string CustomerName,
    string Provider,
    string? PaymentMethod,
    decimal Amount,
    string Currency,
    string Status,
    string? GatewayOrderId,
    string? GatewayPaymentId,
    string? ReceiptNumber,
    string? FailureReason,
    DateTime CreatedAtUtc,
    DateTime? CompletedAtUtc);

public sealed record PaymentPagedQuery : PagedQuery
{
    [Range(1, int.MaxValue, ErrorMessage = "UserId must be a positive integer.")]
    public int? UserId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    public int? ZoneId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "BillId must be a positive integer.")]
    public int? BillId { get; set; }

    public string? Status { get; set; }

    public string? Provider { get; set; }

    public DateOnly? From { get; set; }

    public DateOnly? To { get; set; }

    public override IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        foreach (var error in base.Validate(validationContext)) yield return error;

        if (QueryValidationHelper.ValidateAllowlist(
                Status,
                nameof(Status),
                "Created",
                "PendingVerification",
                "CapturedUnapplied",
                "Succeeded",
                "Failed",
                "Cancelled",
                "Expired") is { } statusErr)
            yield return statusErr;

        if (QueryValidationHelper.ValidateAllowlist(Provider, nameof(Provider), "Mock", "Razorpay") is { } providerErr)
            yield return providerErr;

        if (QueryValidationHelper.ValidateDateRange(From, To) is { } rangeErr)
            yield return rangeErr;

        if (QueryValidationHelper.ValidateAllowlist(
                SortBy,
                nameof(SortBy),
                "createdAtUtc",
                "completedAtUtc",
                "paymentTransactionId",
                "amount",
                "status",
                "provider",
                "billingMonth") is { } sortErr)
            yield return sortErr;
    }
}

public sealed record PaymentReceiptMetadataDto(
    long PaymentTransactionId,
    string ReceiptNumber,
    int BillId,
    string MeterNumber,
    string CustomerName,
    DateOnly BillingMonth,
    decimal Amount,
    string Currency,
    string Provider,
    string? PaymentMethod,
    string? GatewayPaymentId,
    DateTime CompletedAtUtc);

public sealed record PaymentReceiptDocumentDto(
    long PaymentTransactionId,
    string ReceiptNumber,
    int BillId,
    int MeterId,
    string MeterNumber,
    string CustomerName,
    string? CustomerEmail,
    string? ZoneName,
    DateOnly BillingMonth,
    DateOnly BillingPeriodStart,
    DateOnly BillingPeriodEnd,
    decimal TotalConsumption,
    string TariffMode,
    decimal EnergyCharge,
    decimal FixedCharge,
    decimal TaxAmount,
    decimal LateFee,
    decimal BillTotalAmount,
    decimal Amount,
    string Currency,
    string Provider,
    string? PaymentMethod,
    string? GatewayOrderId,
    string? GatewayPaymentId,
    string Status,
    DateTime CreatedAtUtc,
    DateTime? VerifiedAtUtc,
    DateTime CompletedAtUtc);
