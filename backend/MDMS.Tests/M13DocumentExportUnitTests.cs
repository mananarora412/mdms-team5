using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using MDMS.Domain.Constants;
using MDMS.Infrastructure.Services;

namespace MDMS.Tests;

public class M13DocumentExportUnitTests
{
    [Fact]
    public async Task ExportBillPdf_GeneratesValidPdf()
    {
        var svc = new DocumentExportService(
            new StubReportReadService(),
            new StubBillReadService(),
            new StubAuditLogReadService(),
            new StubPaymentReadService(),
            new StubCurrentUserService(),
            new AllowExportEvaluator());

        var file = await svc.ExportBillPdfAsync(1, null, null);
        Assert.NotNull(file);
        Assert.True(file!.Content.Length > 100);
    }

    private sealed class StubCurrentUserService : ICurrentUserService
    {
        public CurrentUserContext? CurrentUser => new(1, MdmsRoles.EnterpriseAdmin, null, "Active");
        public bool IsAuthenticated => true;
        public CurrentUserContext GetRequiredUser() => CurrentUser!;
    }

    private sealed class AllowExportEvaluator : IRolePermissionEvaluator
    {
        public Task<bool> IsGrantedAsync(string roleName, string permissionKey, CancellationToken cancellationToken = default) => Task.FromResult(true);
        public Task EnsureGrantedAsync(CurrentUserContext user, string permissionKey, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task<IReadOnlyDictionary<string, bool>> GetEffectivePermissionsAsync(string roleName, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyDictionary<string, bool>>(new Dictionary<string, bool>());
    }

    private sealed class StubBillReadService : IBillReadService
    {
        public Task<IReadOnlyList<BillDto>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<BillDto?> GetByIdAsync(int id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<BillDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ScopedReadResult<PagedResult<BillListItemDto>>> GetPagedAsync(BillPagedQuery query, CancellationToken cancellationToken = default) => throw new NotImplementedException();

        public Task<BillDetailDto?> GetDetailsAsync(int id, int? userId = null, int? zoneId = null, CancellationToken cancellationToken = default) =>
            Task.FromResult<BillDetailDto?>(new BillDetailDto(
                BillId: 1,
                UserId: 10,
                CustomerName: "Test Customer",
                CustomerEmail: "test@example.com",
                CustomerPhone: "9999999999",
                ZoneId: 1,
                ZoneName: "Mangalore",
                BillingMonth: new DateOnly(2026, 11, 1),
                TotalAmount: 123.45m,
                DueDate: new DateOnly(2026, 12, 5),
                Status: "Pending",
                PaidOn: null,
                CreatedAt: DateTime.UtcNow,
                TotalConsumptionKwh: 50.00m,
                Currency: "INR",
                MeterNumbers: ["MTR-001"],
                BillDays:
                [
                    new BillDayDto(1, 1, new DateOnly(2026, 11, 1), 100m, 10m, 25m)
                ]));
    }

    private sealed class StubReportReadService : IReportReadService
    {
        public Task<ZoneUsageReportDto?> GetZoneUsageReportAsync(int zoneId, DateOnly? from, DateOnly? to, int? meterId, int? userId, PagedQuery pagedQuery, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ZoneComparisonReportDto> GetZoneComparisonReportAsync(string timeRange, DateOnly? from, DateOnly? to, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<MeterUsageReportDto?> GetMeterUsageReportAsync(int meterId, DateOnly? from, DateOnly? to, PagedQuery pagedQuery, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class StubAuditLogReadService : IAuditLogReadService
    {
        public Task<IReadOnlyList<AuditLogDto>> GetAllAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<AuditLogDto?> GetByIdAsync(long id, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<AuditLogDto>> GetByUserAsync(int userId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ScopedReadResult<PagedResult<AuditLogListItemDto>>> GetPagedAsync(AuditLogPagedQuery query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<ScopedReadResult<IReadOnlyList<AuditLogListItemDto>>> GetAllFilteredAsync(AuditLogPagedQuery query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }

    private sealed class StubPaymentReadService : IPaymentReadService
    {
        public Task<ScopedReadResult<PagedResult<PaymentTransactionDto>>> GetPagedAsync(PaymentPagedQuery query, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<MutationResult<PaymentReceiptMetadataDto>> GetReceiptMetadataAsync(long paymentTransactionId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
        public Task<MutationResult<PaymentReceiptDocumentDto>> GetReceiptDocumentAsync(long paymentTransactionId, CancellationToken cancellationToken = default) => throw new NotImplementedException();
    }
}
