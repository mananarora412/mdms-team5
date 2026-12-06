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

public sealed record MeterLifecycleAnalyticsDto(
    int Year,
    int? ZoneId,
    int TotalMeters,
    int ActiveMeters,
    int DeactivatedMeters,
    int PendingMeters,
    bool HasData,
    IReadOnlyList<int> AvailableYears,
    IReadOnlyList<MeterStatusCountDto> Breakdown,
    string SemanticsNote);

public sealed record MeterStatusCountDto(
    string Status,
    int Count,
    decimal Percentage);

public sealed record EnterpriseHeatmapDto(
    string Period,
    int Year,
    int? Month,
    string PeriodLabel,
    DateOnly AsOfDate,
    string Unit,
    decimal MinConsumptionKwh,
    decimal MaxConsumptionKwh,
    bool HasData,
    IReadOnlyList<EnterpriseHeatmapColumnDto> Columns,
    IReadOnlyList<EnterpriseHeatmapRowDto> Rows);

public sealed record EnterpriseHeatmapColumnDto(
    string Key,
    string Label,
    string FullLabel,
    bool IsFuture);

public sealed record EnterpriseHeatmapRowDto(
    int ZoneId,
    string ZoneName,
    string Status,
    decimal TotalConsumptionKwh,
    IReadOnlyList<EnterpriseHeatmapCellDto> Cells);

public sealed record EnterpriseHeatmapCellDto(
    string ColumnKey,
    decimal? ConsumptionKwh,
    string State);
