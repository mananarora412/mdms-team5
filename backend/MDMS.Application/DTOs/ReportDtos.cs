namespace MDMS.Application.DTOs;

public sealed record ZoneUsageReportDto(
    int ZoneId,
    string ZoneName,
    DateOnly From,
    DateOnly To,
    int? MeterId,
    int? UserId,
    string Unit,
    decimal TotalConsumptionKwh,
    decimal AverageDailyConsumptionKwh,
    int MeterCount,
    int ActiveMeterCount,
    int ReadingCount,
    bool HasData,
    IReadOnlyList<ChartPointDto> TrendSeries,
    PagedResult<ZoneUsageReportRowDto> MeterSummaries);

public sealed record ZoneUsageReportRowDto(
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    string Status,
    string? TariffCategory,
    decimal TotalConsumptionKwh,
    decimal AverageDailyKwh,
    int ReadingCount,
    DateTime? LastReadingAt,
    decimal? LastReadingValue);

public sealed record ZoneComparisonReportDto(
    string TimeRange,
    DateOnly From,
    DateOnly To,
    DateOnly PreviousFrom,
    DateOnly PreviousTo,
    string Unit,
    decimal TotalCurrentKwh,
    decimal TotalPreviousKwh,
    decimal NetworkAveragePerMeterKwh,
    bool HasData,
    IReadOnlyList<ZoneComparisonItemDto> Zones);

public sealed record ZoneComparisonItemDto(
    int ZoneId,
    string ZoneName,
    string Status,
    int MeterCount,
    int ActiveMeterCount,
    decimal CurrentTotalKwh,
    decimal PreviousTotalKwh,
    decimal CurrentAvgPerMeterKwh,
    decimal? PreviousAvgPerMeterKwh,
    decimal? ChangePercent,
    bool HasData);

public sealed record MeterUsageReportDto(
    int MeterId,
    string MeterNumber,
    int OwnerUserId,
    string OwnerName,
    int ZoneId,
    string ZoneName,
    string Status,
    string? TariffCategory,
    DateOnly? InstalledDate,
    decimal? LastReading,
    DateOnly From,
    DateOnly To,
    string Unit,
    decimal TotalConsumptionKwh,
    decimal AverageDailyConsumptionKwh,
    int ReadingCount,
    bool HasData,
    IReadOnlyList<ChartPointDto> TrendSeries,
    PagedResult<MeterReadingReportRowDto> Readings);

public sealed record MeterReadingReportRowDto(
    long ReadingId,
    DateTime ReadingTime,
    decimal ReadingValue,
    decimal? Consumption,
    string? Source,
    string? Notes);

public sealed record ExportFileDto(
    byte[] Content,
    string ContentType,
    string FileName);
