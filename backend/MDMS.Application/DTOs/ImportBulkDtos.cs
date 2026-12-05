using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

public sealed record CsvRowError(
    int RowNumber,
    string Field,
    string Message);

public sealed record CustomerImportRowInput(
    int RowNumber,
    string FullName,
    string Email,
    string? Phone = null);

public sealed record CustomerImportPreviewRow(
    int RowNumber,
    string FullName,
    string Email,
    string? Phone,
    bool IsValid,
    IReadOnlyList<string> Errors);

public sealed record CustomerImportPreviewResponse(
    int TotalRows,
    int ValidCount,
    int ErrorCount,
    bool CanConfirm,
    int ZoneId,
    IReadOnlyList<CustomerImportPreviewRow> Rows,
    IReadOnlyList<CsvRowError> Errors);

public sealed record ConfirmCustomerImportRequest(
    [Required(ErrorMessage = "Rows are required.")]
    [MinLength(1, ErrorMessage = "At least one row is required.")]
    IReadOnlyList<CustomerImportRowInput> Rows,
    [StringLength(20, ErrorMessage = "ClientApp cannot exceed 20 characters.")]
    string? ClientApp = null);

public sealed record ImportedCustomerOutcome(
    int RowNumber,
    UserDto User,
    string EmailDeliveryStatus,
    string? EmailDeliveryMessage);

public sealed record ConfirmCustomerImportResponse(
    int ImportedCount,
    IReadOnlyList<ImportedCustomerOutcome> Customers,
    int EmailFailureCount);

public sealed record MeterImportRowInput(
    int RowNumber,
    string MeterNumber,
    string OwnerEmail,
    string? Address = null,
    DateOnly? InstalledDate = null,
    string? TariffCategory = null,
    string Status = "Active",
    decimal? LastReading = null);

public sealed record MeterImportPreviewRow(
    int RowNumber,
    string MeterNumber,
    string OwnerEmail,
    int? OwnerUserId,
    string? Address,
    DateOnly? InstalledDate,
    string? TariffCategory,
    string Status,
    decimal? LastReading,
    bool IsValid,
    IReadOnlyList<string> Errors);

public sealed record MeterImportPreviewResponse(
    int TotalRows,
    int ValidCount,
    int ErrorCount,
    bool CanConfirm,
    int ZoneId,
    IReadOnlyList<MeterImportPreviewRow> Rows,
    IReadOnlyList<CsvRowError> Errors);

public sealed record ConfirmMeterImportRequest(
    [Required(ErrorMessage = "Rows are required.")]
    [MinLength(1, ErrorMessage = "At least one row is required.")]
    IReadOnlyList<MeterImportRowInput> Rows);

public sealed record ConfirmMeterImportResponse(
    int ImportedCount,
    IReadOnlyList<MeterDto> Meters);

public sealed record BulkDeactivateMetersRequest(
    [Required(ErrorMessage = "MeterIds are required.")]
    [MinLength(1, ErrorMessage = "At least one meter ID must be selected.")]
    [MaxLength(500, ErrorMessage = "Cannot bulk deactivate more than 500 meters at once.")]
    IReadOnlyList<int> MeterIds,
    [StringLength(300, ErrorMessage = "Reason cannot exceed 300 characters.")]
    string? Reason = null);

public sealed record BulkMeterOutcome(
    int MeterId,
    string? MeterNumber,
    string Outcome,
    string? ErrorCode = null,
    string? Message = null);

public sealed record BulkMeterDeactivationResponse(
    int RequestedCount,
    int SucceededCount,
    int SkippedCount,
    int FailedCount,
    IReadOnlyList<BulkMeterOutcome> Outcomes);
