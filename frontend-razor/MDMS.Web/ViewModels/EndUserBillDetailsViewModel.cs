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

    public string TotalAmountLabel { get; init; } = string.Empty;

    public string DailyCostSubtotalLabel { get; init; } = string.Empty;

    public string TotalConsumptionLabel { get; init; } = string.Empty;

    public string DueDateLabel { get; init; } = string.Empty;

    public string? PaidOnLabel { get; init; }

    public StatusBadgeViewModel Status { get; init; } = new("Pending");

    public IReadOnlyList<string> MeterNumbers { get; init; } = [];

    public IReadOnlyList<EndUserBillDayRowViewModel> BillDays { get; init; } = [];

    public string BackToBillsUrl { get; init; } = "/user/bills";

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
