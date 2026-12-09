using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IDocumentExportService
{
    Task<ScopedReadResult<ExportFileDto>> ExportZoneUsageAsync(
        int zoneId,
        DateOnly? from,
        DateOnly? to,
        int? meterId,
        int? userId,
        PagedQuery query,
        string format,
        CancellationToken cancellationToken = default);

    Task<ScopedReadResult<ExportFileDto>> ExportMeterUsageAsync(
        int meterId,
        DateOnly? from,
        DateOnly? to,
        PagedQuery query,
        string format,
        CancellationToken cancellationToken = default);

    Task<ExportFileDto> ExportZoneComparisonAsync(
        string timeRange,
        DateOnly? from,
        DateOnly? to,
        string format,
        int? zoneId = null,
        CancellationToken cancellationToken = default);

    Task<ExportFileDto?> ExportBillPdfAsync(
        int billId,
        int? userId,
        int? zoneId,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ExportFileDto>> ExportPaymentReceiptPdfAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default);

    Task<ScopedReadResult<ExportFileDto>> ExportAuditLogsAsync(
        AuditLogPagedQuery query,
        string format,
        CancellationToken cancellationToken = default);
}
