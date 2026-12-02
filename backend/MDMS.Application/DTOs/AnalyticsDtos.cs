namespace MDMS.Application.DTOs;

public sealed record ChartSeriesDto(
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
    IReadOnlyList<ChartPointDto> Points);

public sealed record ChartPointDto(
    string Label,
    DateOnly PeriodStart,
    DateOnly PeriodEnd,
    decimal CurrentKwh,
    decimal PreviousKwh,
    bool HasData);

public sealed record UserStatusAnalyticsDto(
    int Year,
    string? RoleFilter,
    int TotalUsers,
    int ActiveUsers,
    int DeactivatedUsers,
    int PendingUsers,
    bool HasData,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<UserStatusCountDto> Breakdown);

public sealed record UserStatusCountDto(
    string Status,
    int Count,
    decimal Percentage);
