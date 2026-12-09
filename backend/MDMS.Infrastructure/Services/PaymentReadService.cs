using MDMS.Application.DTOs;
using MDMS.Application.Interfaces;
using MDMS.Application.Security;
using MDMS.Infrastructure.Extensions;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Read-only, scope-enforced query service for PaymentTransactions history and succeeded receipt snapshots (S02).
/// Never mutates payment state.
/// </summary>
public sealed class PaymentReadService(
    MdmsDbContext context,
    ICurrentUserService currentUserService,
    IRolePermissionEvaluator? rolePermissionEvaluator = null) : IPaymentReadService
{
    public async Task<ScopedReadResult<PagedResult<PaymentTransactionDto>>> GetPagedAsync(
        PaymentPagedQuery query,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        var effectiveUserId = query.UserId;
        var effectiveZoneId = query.ZoneId;

        if (currentUser is { IsConsumer: true })
        {
            if (rolePermissionEvaluator is not null)
            {
                await rolePermissionEvaluator.EnsureGrantedAsync(currentUser, RolePermissionKeys.PaymentsHistoryView, cancellationToken);
            }

            effectiveUserId = AuthorizationScopeHelper.RequireAuthorizedUserId(currentUser, query.UserId);
            AuthorizationScopeHelper.RejectForeignZoneParameter(currentUser, query.ZoneId);
        }
        else if (currentUser is { IsZoneAdmin: true })
        {
            effectiveZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser, query.ZoneId);
        }

        if (effectiveZoneId.HasValue)
        {
            var zoneExists = await context.Zones
                .AsNoTracking()
                .AnyAsync(z => z.ZoneId == effectiveZoneId.Value, cancellationToken);
            if (!zoneExists)
            {
                return ScopedReadResult<PagedResult<PaymentTransactionDto>>.NotFound("Zone not found");
            }
        }

        if (effectiveUserId.HasValue)
        {
            var userExists = await context.Users
                .AsNoTracking()
                .AnyAsync(u => u.Id == effectiveUserId.Value, cancellationToken);
            if (!userExists)
            {
                return ScopedReadResult<PagedResult<PaymentTransactionDto>>.NotFound("User not found");
            }
        }

        var baseQuery = context.PaymentTransactions.AsNoTracking();

        if (effectiveUserId.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.UserId == effectiveUserId.Value);
        }

        if (effectiveZoneId.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.Bill.Meter.ZoneId == effectiveZoneId.Value);
        }

        if (query.BillId.HasValue)
        {
            baseQuery = baseQuery.Where(t => t.BillId == query.BillId.Value);
        }

        if (!string.IsNullOrWhiteSpace(query.Status))
        {
            var status = query.Status.Trim();
            baseQuery = baseQuery.Where(t => EF.Functions.ILike(t.Status, status));
        }

        if (!string.IsNullOrWhiteSpace(query.Provider))
        {
            var provider = query.Provider.Trim();
            baseQuery = baseQuery.Where(t => EF.Functions.ILike(t.Provider, provider));
        }

        if (query.From.HasValue)
        {
            var fromUtc = ReportingTimeHelper.IstDayStartUtc(query.From.Value);
            baseQuery = baseQuery.Where(t => t.CreatedAtUtc >= fromUtc);
        }

        if (query.To.HasValue)
        {
            var toExclusiveUtc = ReportingTimeHelper.IstDayEndExclusiveUtc(query.To.Value);
            baseQuery = baseQuery.Where(t => t.CreatedAtUtc < toExclusiveUtc);
        }

        if (query.NormalizedSearch is { } search)
        {
            var pattern = SearchPatternHelper.ToContainsPattern(search);
            baseQuery = baseQuery.Where(t =>
                (t.ReceiptNumber != null && EF.Functions.ILike(t.ReceiptNumber, pattern))
                || (t.GatewayPaymentId != null && EF.Functions.ILike(t.GatewayPaymentId, pattern))
                || (t.GatewayOrderId != null && EF.Functions.ILike(t.GatewayOrderId, pattern))
                || (t.PaymentMethod != null && EF.Functions.ILike(t.PaymentMethod, pattern))
                || EF.Functions.ILike(t.Provider, pattern)
                || EF.Functions.ILike(t.Status, pattern)
                || EF.Functions.ILike(t.Bill.Meter.MeterNumber, pattern)
                || EF.Functions.ILike(t.User.FullName, pattern));
        }

        var desc = SearchPatternHelper.IsDescending(query.SortDir, defaultDesc: true);
        var sortBy = query.SortBy?.Trim().ToLowerInvariant();

        var ordered = sortBy switch
        {
            "paymenttransactionid" => desc
                ? baseQuery.OrderByDescending(t => t.PaymentTransactionId)
                : baseQuery.OrderBy(t => t.PaymentTransactionId),
            "completedatutc" => desc
                ? baseQuery.OrderByDescending(t => t.CompletedAtUtc ?? t.CreatedAtUtc).ThenByDescending(t => t.PaymentTransactionId)
                : baseQuery.OrderBy(t => t.CompletedAtUtc ?? t.CreatedAtUtc).ThenBy(t => t.PaymentTransactionId),
            "amount" => desc
                ? baseQuery.OrderByDescending(t => t.Amount).ThenByDescending(t => t.PaymentTransactionId)
                : baseQuery.OrderBy(t => t.Amount).ThenBy(t => t.PaymentTransactionId),
            "status" => desc
                ? baseQuery.OrderByDescending(t => t.Status).ThenByDescending(t => t.PaymentTransactionId)
                : baseQuery.OrderBy(t => t.Status).ThenBy(t => t.PaymentTransactionId),
            "provider" => desc
                ? baseQuery.OrderByDescending(t => t.Provider).ThenByDescending(t => t.PaymentTransactionId)
                : baseQuery.OrderBy(t => t.Provider).ThenBy(t => t.PaymentTransactionId),
            "billingmonth" => desc
                ? baseQuery.OrderByDescending(t => t.Bill.BillingMonth).ThenByDescending(t => t.PaymentTransactionId)
                : baseQuery.OrderBy(t => t.Bill.BillingMonth).ThenBy(t => t.PaymentTransactionId),
            _ => desc
                ? baseQuery.OrderByDescending(t => t.CreatedAtUtc).ThenByDescending(t => t.PaymentTransactionId)
                : baseQuery.OrderBy(t => t.CreatedAtUtc).ThenBy(t => t.PaymentTransactionId)
        };

        var projected = ordered.Select(t => new PaymentTransactionDto(
            t.PaymentTransactionId,
            t.BillId,
            t.Bill.MeterId,
            t.Bill.Meter.MeterNumber,
            t.Bill.BillingMonth,
            t.UserId,
            t.User.FullName,
            t.Provider,
            t.PaymentMethod,
            t.Amount,
            t.Currency,
            t.Status,
            t.GatewayOrderId,
            t.GatewayPaymentId,
            t.ReceiptNumber,
            t.FailureReason,
            t.CreatedAtUtc,
            t.CompletedAtUtc));

        return ScopedReadResult<PagedResult<PaymentTransactionDto>>.Ok(
            await projected.ToPagedResultAsync(query, cancellationToken));
    }

    public async Task<MutationResult<PaymentReceiptMetadataDto>> GetReceiptMetadataAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default)
    {
        var documentResult = await GetReceiptDocumentAsync(paymentTransactionId, cancellationToken);
        if (!documentResult.Succeeded || documentResult.Value is null)
        {
            return new MutationResult<PaymentReceiptMetadataDto>(false, null, documentResult.Error);
        }

        var d = documentResult.Value;
        return MutationResult<PaymentReceiptMetadataDto>.Ok(new PaymentReceiptMetadataDto(
            d.PaymentTransactionId,
            d.ReceiptNumber,
            d.BillId,
            d.MeterNumber,
            d.CustomerName,
            d.BillingMonth,
            d.Amount,
            d.Currency,
            d.Provider,
            d.PaymentMethod,
            d.GatewayPaymentId,
            d.CompletedAtUtc));
    }

    public async Task<MutationResult<PaymentReceiptDocumentDto>> GetReceiptDocumentAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default)
    {
        if (paymentTransactionId <= 0)
        {
            return MutationResult<PaymentReceiptDocumentDto>.ValidationError(
                "id",
                "Payment transaction ID must be a positive integer.",
                "invalid_payment_id");
        }

        var currentUser = AuthorizationScopeHelper.ResolveScopeUser(currentUserService);
        if (currentUser.IsConsumer && rolePermissionEvaluator is not null)
        {
            await rolePermissionEvaluator.EnsureGrantedAsync(currentUser, RolePermissionKeys.PaymentsReceiptDownload, cancellationToken);
        }

        var row = await context.PaymentTransactions
            .AsNoTracking()
            .Where(t => t.PaymentTransactionId == paymentTransactionId)
            .Select(t => new
            {
                t.PaymentTransactionId,
                t.UserId,
                MeterZoneId = t.Bill.Meter.ZoneId,
                t.Status,
                t.ReceiptNumber,
                t.BillId,
                t.Bill.MeterId,
                MeterNumber = t.Bill.Meter.MeterNumber,
                CustomerName = t.User.FullName,
                CustomerEmail = t.User.Email,
                t.Bill.BillingMonth,
                t.Bill.BillingPeriodStart,
                t.Bill.BillingPeriodEnd,
                t.Bill.TotalConsumption,
                t.Bill.TariffMode,
                t.Bill.EnergyCharge,
                t.Bill.FixedCharge,
                t.Bill.TaxAmount,
                t.Bill.LateFee,
                BillTotalAmount = t.Bill.TotalAmount,
                t.Amount,
                t.Currency,
                t.Provider,
                t.PaymentMethod,
                t.GatewayOrderId,
                t.GatewayPaymentId,
                t.CreatedAtUtc,
                t.VerifiedAtUtc,
                t.CompletedAtUtc
            })
            .FirstOrDefaultAsync(cancellationToken);

        if (row is null)
        {
            return MutationResult<PaymentReceiptDocumentDto>.NotFound($"Payment transaction {paymentTransactionId} was not found.");
        }

        if (currentUser is { IsConsumer: true } && row.UserId != currentUser.UserId)
        {
            return MutationResult<PaymentReceiptDocumentDto>.Forbidden("You do not have permission to access another customer's payment receipt.");
        }

        if (currentUser is { IsZoneAdmin: true })
        {
            var authorizedZoneId = AuthorizationScopeHelper.RequireAuthorizedZoneId(currentUser);
            if (row.MeterZoneId != authorizedZoneId)
            {
                return MutationResult<PaymentReceiptDocumentDto>.Forbidden("You do not have permission to access a payment receipt from another zone.");
            }
        }

        if (!string.Equals(row.Status, "Succeeded", StringComparison.Ordinal))
        {
            return MutationResult<PaymentReceiptDocumentDto>.Conflict(
                "payment_receipt_unavailable",
                "Payment receipt is unavailable.",
                $"Receipts can only be downloaded for succeeded payments (current status: '{row.Status}').");
        }

        var zoneName = await context.Zones
            .AsNoTracking()
            .Where(z => z.ZoneId == row.MeterZoneId)
            .Select(z => z.ZoneName)
            .FirstOrDefaultAsync(cancellationToken);

        var completedAtUtc = row.CompletedAtUtc ?? row.VerifiedAtUtc ?? row.CreatedAtUtc;
        var receiptNumber = !string.IsNullOrWhiteSpace(row.ReceiptNumber)
            ? row.ReceiptNumber
            : $"RCP-{completedAtUtc:yyyy}-{row.PaymentTransactionId:D6}";

        return MutationResult<PaymentReceiptDocumentDto>.Ok(new PaymentReceiptDocumentDto(
            PaymentTransactionId: row.PaymentTransactionId,
            ReceiptNumber: receiptNumber,
            BillId: row.BillId,
            MeterId: row.MeterId,
            MeterNumber: row.MeterNumber,
            CustomerName: row.CustomerName,
            CustomerEmail: row.CustomerEmail,
            ZoneName: zoneName,
            BillingMonth: row.BillingMonth,
            BillingPeriodStart: row.BillingPeriodStart,
            BillingPeriodEnd: row.BillingPeriodEnd,
            TotalConsumption: row.TotalConsumption,
            TariffMode: row.TariffMode,
            EnergyCharge: row.EnergyCharge,
            FixedCharge: row.FixedCharge,
            TaxAmount: row.TaxAmount,
            LateFee: row.LateFee,
            BillTotalAmount: row.BillTotalAmount,
            Amount: row.Amount,
            Currency: row.Currency,
            Provider: row.Provider,
            PaymentMethod: row.PaymentMethod,
            GatewayOrderId: row.GatewayOrderId,
            GatewayPaymentId: row.GatewayPaymentId,
            Status: row.Status,
            CreatedAtUtc: row.CreatedAtUtc,
            VerifiedAtUtc: row.VerifiedAtUtc,
            CompletedAtUtc: completedAtUtc));
    }
}
