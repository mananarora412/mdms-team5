using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface ICsvImportService
{
    byte[] GetCustomerTemplateCsv();

    byte[] GetMeterTemplateCsv();

    Task<MutationResult<CustomerImportPreviewResponse>> PreviewCustomersCsvAsync(
        Stream csvStream,
        string fileName,
        string? contentType,
        long fileLength,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ConfirmCustomerImportResponse>> ConfirmCustomersImportAsync(
        ConfirmCustomerImportRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<MeterImportPreviewResponse>> PreviewMetersCsvAsync(
        Stream csvStream,
        string fileName,
        string? contentType,
        long fileLength,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ConfirmMeterImportResponse>> ConfirmMetersImportAsync(
        ConfirmMeterImportRequest request,
        CancellationToken cancellationToken = default);
}

public interface IMeterExportAndBulkService
{
    Task<ScopedReadResult<byte[]>> ExportMetersCsvAsync(
        MeterPagedQuery query,
        CancellationToken cancellationToken = default);

    Task<MutationResult<BulkMeterDeactivationResponse>> BulkDeactivateAsync(
        BulkDeactivateMetersRequest request,
        CancellationToken cancellationToken = default);
}
