namespace MDMS.Web.Services.ApiClient;

// These records mirror the JSON returned by the backend. They intentionally live
// in the frontend project so MVC remains independent from backend assemblies.
public sealed record ZoneApiResponse(
    int ZoneId,
    string ZoneName,
    string? Location,
    string? Pincode,
    string? Description,
    string Status,
    DateTime? CreatedAt,
    int? AdminUserId);

public sealed record UserApiResponse(
    int UserId,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    string Status,
    int? ZoneId,
    DateTime? CreatedAt);

public sealed record EndUserDashboardApiResponse(
    int UserId,
    string CustomerName,
    int? ZoneId,
    string? ZoneName,
    int MeterCount,
    int ActiveMeterCount,
    int? SourceMeterId,
    string? SourceMeterNumber,
    DateTime? LastSyncedAt,
    string? LastReadingSource,
    DateOnly? LatestReadingDate,
    decimal CurrentConsumptionKwh,
    decimal LatestDayConsumptionKwh,
    bool HasConsumptionData,
    int? CurrentBillId,
    DateOnly? CurrentBillingMonth,
    decimal? CurrentBillAmount,
    DateOnly? CurrentBillDueDate,
    string? CurrentBillStatus,
    decimal OutstandingBalance,
    int UnpaidBillCount,
    decimal? LastPaymentAmount,
    DateOnly? LastPaidOn,
    string Unit,
    string Currency,
    IReadOnlyList<EndUserDashboardMeterApiResponse> Meters);

public sealed record EndUserDashboardMeterApiResponse(
    int MeterId,
    string MeterNumber,
    string Status,
    string? TariffCategory,
    decimal? LastReading,
    DateTime? LastSyncedAt,
    string? LastReadingSource);

public sealed record ChartSeriesApiResponse(
    string Scope,
    int? ScopeId,
    int? MeterId,
    string TimeRange,
    string Granularity,
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string Unit,
    decimal TotalCurrentKwh,
    decimal TotalPreviousKwh,
    decimal AveragePerBucketKwh,
    decimal? ChangePercent,
    string? PeakLabel,
    decimal? PeakKwh,
    bool HasData,
    IReadOnlyList<ChartPointApiResponse> Points);

public sealed record ChartPointApiResponse(
    string Label,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal CurrentKwh,
    decimal PreviousKwh,
    bool HasData);

public sealed record PagedApiResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    int TotalCount,
    int TotalPages,
    bool HasPrevious,
    bool HasNext);

public sealed record BillListItemApiResponse(
    int BillId,
    int UserId,
    string CustomerName,
    int? ZoneId,
    string? ZoneName,
    DateOnly BillingMonth,
    decimal TotalAmount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    DateTime? CreatedAt,
    decimal TotalConsumptionKwh,
    int BillDayCount);

public sealed record BillDayApiResponse(
    int BillDayId,
    int BillId,
    DateOnly ReadingDate,
    decimal MeterReading,
    decimal Consumption,
    decimal Cost);

public sealed record BillDetailApiResponse(
    int BillId,
    int UserId,
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone,
    int? ZoneId,
    string? ZoneName,
    DateOnly BillingMonth,
    decimal TotalAmount,
    DateOnly DueDate,
    string Status,
    DateOnly? PaidOn,
    DateTime? CreatedAt,
    decimal TotalConsumptionKwh,
    string Currency,
    IReadOnlyList<string> MeterNumbers,
    IReadOnlyList<BillDayApiResponse> BillDays);

public sealed record MeterListItemApiResponse(
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    int ZoneId,
    string ZoneName,
    string? Address,
    string Status,
    DateOnly? InstalledDate,
    string? TariffCategory,
    decimal? LastReading);

public sealed record MeterReadingListItemApiResponse(
    long ReadingId,
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    int ZoneId,
    string ZoneName,
    DateTime ReadingTime,
    decimal ReadingValue,
    decimal? Consumption,
    string? Source,
    string? Notes);

public sealed record NotificationListItemApiResponse(
    int NotificationId,
    int UserId,
    string UserName,
    string Title,
    string? Message,
    string? Type,
    bool IsRead,
    DateTime? CreatedAt);

public sealed record UserNotificationPreferenceApiResponse(
    int PreferenceId,
    int UserId,
    string FullName,
    string Email,
    bool EmailNotifications,
    bool SmsNotifications,
    DateTime? UpdatedAt);
