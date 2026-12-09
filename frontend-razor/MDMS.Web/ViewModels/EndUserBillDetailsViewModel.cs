namespace MDMS.Web.ViewModels;

public sealed class EndUserBillDetailsViewModel
{
    public int? UserId { get; init; }

    public int BillId { get; init; }

    public string CustomerName { get; init; } = string.Empty;

    public string CustomerEmail { get; init; } = string.Empty;

    public string? CustomerPhone { get; init; }

    public string? ZoneName { get; init; }

    public string BillingMonthLabel { get; init; } = string.Empty;

    public string BillingPeriodLabel { get; init; } = string.Empty;

    public string TariffModeLabel { get; init; } = "—";

    public string TotalAmountLabel { get; init; } = string.Empty;

    public decimal TotalAmountValue { get; init; }

    public decimal? LateFeeValue { get; init; }

    public string Currency { get; init; } = "INR";

    public bool IsPayable { get; init; }

    public string DailyCostSubtotalLabel { get; init; } = string.Empty;

    public string DailyConsumptionSubtotalLabel { get; init; } = string.Empty;

    public string TotalConsumptionLabel { get; init; } = string.Empty;

    public bool HasChargeBreakdown { get; init; }

    public string EnergyChargeLabel { get; init; } = "—";

    public string FixedChargeLabel { get; init; } = "—";

    public string TaxAmountLabel { get; init; } = "—";

    public string LateFeeLabel { get; init; } = "—";

    public bool HasLateFee { get; init; }

    public string DueDateLabel { get; init; } = string.Empty;

    public string? PaidOnLabel { get; init; }

    public StatusBadgeViewModel Status { get; init; } = new("Pending");

    public IReadOnlyList<string> MeterNumbers { get; init; } = [];

    public IReadOnlyList<EndUserBillDayRowViewModel> BillDays { get; init; } = [];

    public IReadOnlyList<EndUserPaymentHistoryRowViewModel> BillPayments { get; init; } = [];

    public string BackToBillsUrl { get; init; } = "/user/bills";

    public string PaymentHistoryUrl { get; init; } = "/user/bills?tab=history";

    public bool IsNotFound { get; init; }

    public string? ErrorMessage { get; init; }

    public RoleNavigationViewModel? Navigation { get; init; }
}

public sealed record EndUserBillDayRowViewModel(
    int BillDayId,
    string ReadingDateLabel,
    string MeterReadingLabel,
    string ConsumptionLabel,
    string CostLabel);
