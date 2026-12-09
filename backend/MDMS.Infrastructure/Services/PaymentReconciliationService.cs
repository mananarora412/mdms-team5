using MDMS.Application.Billing;
using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Application.Payments;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Webhook-independent bounded payment reconciliation service (M07.3 — Manan).
/// Recovers missed callbacks, pending verifications, ambiguous orders, and captured-after-expiry payments.
/// </summary>
public sealed class PaymentReconciliationService(
    MdmsDbContext dbContext,
    RazorpayPaymentGateway razorpayGateway,
    ITariffSnapshotProvider snapshotProvider,
    IAuditWriter auditWriter,
    IBusinessEventPublisher businessEventPublisher,
    TimeProvider timeProvider,
    IOptions<PaymentOptions> paymentOptions,
    IOptions<RazorpayOptions> razorpayOptions,
    IOptions<PaymentReconciliationOptions> reconciliationOptions,
    ILogger<PaymentReconciliationService> logger,
    IRealtimeNotifier? realtimeNotifier = null) : IPaymentReconciliationService
{
    private const string ReconciledMarkerPrefix = "[Reconciled:";

    private readonly PaymentOptions _paymentOptions = paymentOptions.Value;
    private readonly RazorpayOptions _razorpayOptions = razorpayOptions.Value;
    private readonly PaymentReconciliationOptions _options = reconciliationOptions.Value;

    public async Task<PaymentReconciliationResult> ReconcilePendingPaymentsAsync(CancellationToken cancellationToken = default)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var activeGraceCutoff = utcNow.AddMinutes(-2);
        var expiredLookbackCutoff = utcNow.AddHours(-_options.ExpiredOrderLookbackHours);

        var candidates = await dbContext.PaymentTransactions
            .AsNoTracking()
            .Where(p =>
                (p.Status == "PendingVerification")
                || (p.Status == "Created" && (
                    (p.ExpiresAtUtc != null && p.ExpiresAtUtc <= utcNow)
                    || (p.Provider == RazorpayPaymentGateway.Provider && p.CreatedAtUtc <= activeGraceCutoff)))
                || (p.Provider == RazorpayPaymentGateway.Provider
                    && p.Status == "Expired"
                    && p.GatewayOrderId != null
                    && (p.ExpiresAtUtc ?? p.CreatedAtUtc) >= expiredLookbackCutoff
                    && (p.ReconciliationNote == null || !p.ReconciliationNote.StartsWith(ReconciledMarkerPrefix))))
            .OrderBy(p => p.CreatedAtUtc)
            .ThenBy(p => p.PaymentTransactionId)
            .Take(_options.BatchSize)
            .Select(p => new CandidateTransaction(
                p.PaymentTransactionId,
                p.BillId,
                p.Provider,
                p.Status,
                p.GatewayOrderId,
                p.ExpiresAtUtc))
            .ToListAsync(cancellationToken);

        if (candidates.Count == 0)
        {
            return new PaymentReconciliationResult(0, 0, 0, 0, 0, 0, 0);
        }

        var settled = 0;
        var capturedUnapplied = 0;
        var expired = 0;
        var failed = 0;
        var stillPending = 0;
        var errors = 0;

        foreach (var candidate in candidates)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var outcome = await ReconcileCandidateAsync(candidate, cancellationToken);
                switch (outcome)
                {
                    case CandidateOutcome.Settled:
                        settled++;
                        break;
                    case CandidateOutcome.CapturedUnapplied:
                        capturedUnapplied++;
                        break;
                    case CandidateOutcome.Expired:
                        expired++;
                        break;
                    case CandidateOutcome.Failed:
                        failed++;
                        break;
                    case CandidateOutcome.StillPending:
                        stillPending++;
                        break;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                errors++;
                logger.LogError(
                    ex,
                    "Failed to reconcile PaymentTransaction {PaymentTransactionId} for Bill {BillId}.",
                    candidate.PaymentTransactionId,
                    candidate.BillId);
            }
            finally
            {
                dbContext.ChangeTracker.Clear();
            }
        }

        return new PaymentReconciliationResult(
            ScannedCount: candidates.Count,
            SettledCount: settled,
            CapturedUnappliedCount: capturedUnapplied,
            ExpiredCount: expired,
            FailedCount: failed,
            StillPendingCount: stillPending,
            ErrorCount: errors);
    }

    private async Task<CandidateOutcome> ReconcileCandidateAsync(
        CandidateTransaction candidate,
        CancellationToken cancellationToken)
    {
        var utcNow = timeProvider.GetUtcNow().UtcDateTime;

        if (string.Equals(candidate.Provider, MockPaymentGateway.Provider, StringComparison.Ordinal))
        {
            return await ReconcileMockCandidateAsync(candidate, utcNow, cancellationToken);
        }

        if (!string.Equals(candidate.Provider, RazorpayPaymentGateway.Provider, StringComparison.Ordinal))
        {
            return CandidateOutcome.StillPending;
        }

        if (!_paymentOptions.EnableRazorpay ||
            !RazorpayOptions.TryValidate(_razorpayOptions, razorpayEnabled: true, out _))
        {
            return CandidateOutcome.StillPending;
        }

        if (string.IsNullOrWhiteSpace(candidate.GatewayOrderId))
        {
            return await ReconcileRazorpayWithoutOrderIdAsync(candidate, utcNow, cancellationToken);
        }

        // Fetch authoritative Razorpay order payments OUTSIDE any database transaction.
        var orderPayments = await FetchOrderPaymentsWithRetryAsync(candidate.GatewayOrderId, cancellationToken);
        if (!orderPayments.Succeeded)
        {
            return CandidateOutcome.StillPending;
        }

        var capturedItems = orderPayments.Items
            .Where(i => string.Equals(i.Status, "captured", StringComparison.OrdinalIgnoreCase) && i.Captured && !string.IsNullOrWhiteSpace(i.Id))
            .ToList();

        if (capturedItems.Count > 0)
        {
            return await ApplyRazorpayCapturesAsync(candidate, capturedItems, utcNow, cancellationToken);
        }

        var pendingItem = orderPayments.Items.FirstOrDefault(i =>
            string.Equals(i.Status, "authorized", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(i.Status, "created", StringComparison.OrdinalIgnoreCase));

        if (pendingItem is not null)
        {
            return await MarkRazorpayPendingAuthorizationAsync(candidate, pendingItem, utcNow, cancellationToken);
        }

        var failedItem = orderPayments.Items.FirstOrDefault(i =>
            string.Equals(i.Status, "failed", StringComparison.OrdinalIgnoreCase));

        return await FinalizeRazorpayWithoutCaptureAsync(candidate, failedItem, utcNow, cancellationToken);
    }

    private async Task<CandidateOutcome> ReconcileMockCandidateAsync(
        CandidateTransaction candidate,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (!candidate.ExpiresAtUtc.HasValue || candidate.ExpiresAtUtc.Value > utcNow)
        {
            return CandidateOutcome.StillPending;
        }

        await using var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var bill = await dbContext.Bills
            .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {candidate.BillId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);
        var tx = await dbContext.PaymentTransactions
            .FromSqlInterpolated($"SELECT * FROM \"PaymentTransactions\" WHERE \"PaymentTransactionId\" = {candidate.PaymentTransactionId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

        if (bill is null || tx is null || tx.Status is not ("Created" or "PendingVerification"))
        {
            await dbTx.RollbackAsync(cancellationToken);
            return CandidateOutcome.StillPending;
        }

        if (!tx.ExpiresAtUtc.HasValue || tx.ExpiresAtUtc.Value > utcNow)
        {
            await dbTx.RollbackAsync(cancellationToken);
            return CandidateOutcome.StillPending;
        }

        tx.Status = "Expired";
        tx.FailureCode = "order_expired";
        tx.FailureReason = "Mock payment order expired before completion.";
        tx.CompletedAtUtc ??= utcNow;
        tx.ConcurrencyStamp = Guid.NewGuid();

        auditWriter.Add(new AuditEntry(
            ActorUserId: null,
            Action: "Payment.ReconcileExpired",
            Resource: $"Bill:{bill.BillId}",
            Status: "Expired",
            Details: $"Expired stale Mock payment order {tx.PaymentTransactionId}.",
            TimestampUtc: utcNow));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dbTx.CommitAsync(cancellationToken);
        return CandidateOutcome.Expired;
    }

    private async Task<CandidateOutcome> ReconcileRazorpayWithoutOrderIdAsync(
        CandidateTransaction candidate,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (!candidate.ExpiresAtUtc.HasValue || candidate.ExpiresAtUtc.Value > utcNow)
        {
            return CandidateOutcome.StillPending;
        }

        await using var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var bill = await dbContext.Bills
            .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {candidate.BillId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);
        var tx = await dbContext.PaymentTransactions
            .FromSqlInterpolated($"SELECT * FROM \"PaymentTransactions\" WHERE \"PaymentTransactionId\" = {candidate.PaymentTransactionId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

        if (bill is null || tx is null || tx.Status is not ("Created" or "PendingVerification") || !string.IsNullOrWhiteSpace(tx.GatewayOrderId))
        {
            await dbTx.RollbackAsync(cancellationToken);
            return CandidateOutcome.StillPending;
        }

        tx.Status = "Expired";
        tx.FailureCode ??= "order_expired";
        tx.FailureReason ??= "Ambiguous Razorpay order creation expired without a gateway order ID.";
        tx.ReconciliationNote = $"[Reconciled:NoOrderId] Expired at {utcNow:O} without GatewayOrderId.";
        tx.CompletedAtUtc ??= utcNow;
        tx.ConcurrencyStamp = Guid.NewGuid();

        auditWriter.Add(new AuditEntry(
            ActorUserId: null,
            Action: "Payment.ReconcileExpired",
            Resource: $"Bill:{bill.BillId}",
            Status: "Expired",
            Details: $"Expired ambiguous Razorpay reservation {tx.PaymentTransactionId} with no GatewayOrderId.",
            TimestampUtc: utcNow));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dbTx.CommitAsync(cancellationToken);
        return CandidateOutcome.Expired;
    }

    private async Task<CandidateOutcome> ApplyRazorpayCapturesAsync(
        CandidateTransaction candidate,
        List<RazorpayPaymentGateway.RazorpayOrderPaymentItem> capturedItems,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        var correlationId = Guid.NewGuid();
        int? settledUserId = null;
        int? settledBillId = null;
        CandidateOutcome outcome;

        await using (var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            // Consistent lock ordering: Bills FIRST, then PaymentTransactions.
            var bill = await dbContext.Bills
                .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {candidate.BillId} FOR UPDATE")
                .FirstOrDefaultAsync(cancellationToken);
            var tx = await dbContext.PaymentTransactions
                .FromSqlInterpolated($"SELECT * FROM \"PaymentTransactions\" WHERE \"PaymentTransactionId\" = {candidate.PaymentTransactionId} FOR UPDATE")
                .FirstOrDefaultAsync(cancellationToken);

            if (bill is null || tx is null)
            {
                await dbTx.RollbackAsync(cancellationToken);
                return CandidateOutcome.StillPending;
            }

            if (string.Equals(tx.Status, "Succeeded", StringComparison.Ordinal))
            {
                await dbTx.RollbackAsync(cancellationToken);
                return CandidateOutcome.StillPending;
            }

            var billExpectedMinorUnits = CurrencyMinorUnitHelper.ToMinorUnits(bill.TotalAmount, bill.Currency);
            var billCurrency = CurrencyMinorUnitHelper.NormalizeSupportedCurrency(bill.Currency);

            var primaryCapture = capturedItems.FirstOrDefault(i =>
                i.Amount == tx.AmountMinorUnits &&
                string.Equals(i.Currency, tx.Currency, StringComparison.OrdinalIgnoreCase))
                ?? capturedItems[0];

            var extraCaptures = capturedItems
                .Where(i => !string.Equals(i.Id, primaryCapture.Id, StringComparison.Ordinal))
                .Select(i => i.Id!)
                .ToList();

            var mappedMethod = MapMethod(primaryCapture.Method) ?? tx.PaymentMethod;
            var hasOtherSucceeded = await dbContext.PaymentTransactions
                .AsNoTracking()
                .AnyAsync(
                    p => p.BillId == bill.BillId
                        && p.PaymentTransactionId != tx.PaymentTransactionId
                        && p.Status == "Succeeded",
                    cancellationToken);

            var isBillPaidOrConflict = string.Equals(bill.Status, "Paid", StringComparison.Ordinal) || hasOtherSucceeded;
            var isAmountOrCurrencyMismatch =
                tx.ReservedAmount != bill.TotalAmount
                || tx.Amount != bill.TotalAmount
                || primaryCapture.Amount != billExpectedMinorUnits
                || !string.Equals(primaryCapture.Currency, billCurrency, StringComparison.OrdinalIgnoreCase);

            if (isBillPaidOrConflict || isAmountOrCurrencyMismatch)
            {
                var conflictCode = isBillPaidOrConflict
                    ? "bill_already_paid"
                    : (primaryCapture.Amount != tx.AmountMinorUnits ? "razorpay_payment_mismatch" : "bill_amount_updated");
                var conflictReason = isBillPaidOrConflict
                    ? "Payment was captured at Razorpay, but the bill is already Paid."
                    : "Payment was captured at Razorpay, but the captured amount does not match the current bill total.";

                PaymentSettlementCore.MarkCapturedUnapplied(
                    tx,
                    gatewayPaymentId: primaryCapture.Id!,
                    gatewaySignature: null,
                    paymentMethod: mappedMethod,
                    conflictCode: conflictCode,
                    conflictReason: conflictReason,
                    utcNow: utcNow);

                if (extraCaptures.Count > 0)
                {
                    tx.ReconciliationNote = $"{tx.ReconciliationNote} Additional captures: {string.Join(", ", extraCaptures)}.";
                }

                auditWriter.Add(new AuditEntry(
                    ActorUserId: null,
                    Action: "Payment.CapturedUnapplied",
                    Resource: $"Bill:{bill.BillId}",
                    Status: "CapturedUnapplied",
                    Details: $"Reconciliation preserved captured payment {primaryCapture.Id} as CapturedUnapplied for Tx {tx.PaymentTransactionId}: {conflictCode}",
                    TimestampUtc: utcNow));

                await dbContext.SaveChangesAsync(cancellationToken);
                await dbTx.CommitAsync(cancellationToken);
                return CandidateOutcome.CapturedUnapplied;
            }

            var meterZoneId = await dbContext.Meters
                .AsNoTracking()
                .Where(m => m.MeterId == bill.MeterId)
                .Select(m => m.ZoneId)
                .FirstAsync(cancellationToken);

            var (_, _, timeZoneId) = await snapshotProvider.GetActiveBillingContextAsync(cancellationToken);
            var businessTimeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(timeZoneId);

            await PaymentSettlementCore.SettleSuccessfulPaymentInActiveTransactionAsync(
                dbContext,
                auditWriter,
                businessEventPublisher,
                tx,
                bill,
                meterZoneId,
                actorUserId: null,
                paymentMethod: mappedMethod,
                gatewayPaymentId: primaryCapture.Id!,
                gatewaySignature: null,
                businessTimeZone: businessTimeZone,
                utcNow: utcNow,
                correlationId: correlationId,
                cancellationToken: cancellationToken);

            if (extraCaptures.Count > 0)
            {
                var extraIds = string.Join(", ", extraCaptures);
                tx.ReconciliationNote = $"Additional external Razorpay captures detected on order {tx.GatewayOrderId}: {extraIds}.";
                auditWriter.Add(new AuditEntry(
                    ActorUserId: null,
                    Action: "Payment.DuplicateExternalCapture",
                    Resource: $"Bill:{bill.BillId}",
                    Status: "Warning",
                    Details: $"Bill {bill.BillId} settled via {primaryCapture.Id}; additional captures detected: {extraIds}.",
                    TimestampUtc: utcNow));
            }
            else if (string.Equals(candidate.Status, "Expired", StringComparison.Ordinal))
            {
                tx.ReconciliationNote = $"Recovered captured Razorpay payment {primaryCapture.Id} after local reservation expiry at {utcNow:O}.";
            }

            try
            {
                await dbContext.SaveChangesAsync(cancellationToken);
                await dbTx.CommitAsync(cancellationToken);
                settledUserId = bill.UserId;
                settledBillId = bill.BillId;
                outcome = CandidateOutcome.Settled;
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();

                // Another transaction settled the bill concurrently; preserve capture evidence as CapturedUnapplied.
                outcome = await PreserveCapturedUnappliedFallbackAsync(
                    candidate.BillId,
                    candidate.PaymentTransactionId,
                    primaryCapture.Id!,
                    mappedMethod,
                    utcNow,
                    cancellationToken);
            }
        }

        if (settledUserId.HasValue && settledBillId.HasValue)
        {
            await PaymentSettlementCore.PublishRealtimeInvalidationBestEffortAsync(
                realtimeNotifier,
                logger,
                "PaymentCompleted",
                settledUserId.Value,
                settledBillId.Value,
                utcNow,
                correlationId);
        }

        return outcome;
    }

    private async Task<CandidateOutcome> PreserveCapturedUnappliedFallbackAsync(
        int billId,
        long txId,
        string gatewayPaymentId,
        string? paymentMethod,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        await using var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var bill = await dbContext.Bills
            .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {billId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);
        var tx = await dbContext.PaymentTransactions
            .FromSqlInterpolated($"SELECT * FROM \"PaymentTransactions\" WHERE \"PaymentTransactionId\" = {txId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

        if (bill is null || tx is null || string.Equals(tx.Status, "Succeeded", StringComparison.Ordinal))
        {
            await dbTx.RollbackAsync(cancellationToken);
            return CandidateOutcome.StillPending;
        }

        PaymentSettlementCore.MarkCapturedUnapplied(
            tx,
            gatewayPaymentId,
            gatewaySignature: null,
            paymentMethod,
            conflictCode: "bill_already_paid",
            conflictReason: "Payment was captured at Razorpay, but another payment already settled this bill.",
            utcNow);

        auditWriter.Add(new AuditEntry(
            ActorUserId: null,
            Action: "Payment.CapturedUnapplied",
            Resource: $"Bill:{bill.BillId}",
            Status: "CapturedUnapplied",
            Details: $"Concurrent settlement conflict; preserved captured payment {gatewayPaymentId} on Tx {tx.PaymentTransactionId}.",
            TimestampUtc: utcNow));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dbTx.CommitAsync(cancellationToken);
        return CandidateOutcome.CapturedUnapplied;
    }

    private async Task<CandidateOutcome> MarkRazorpayPendingAuthorizationAsync(
        CandidateTransaction candidate,
        RazorpayPaymentGateway.RazorpayOrderPaymentItem pendingItem,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        await using var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var bill = await dbContext.Bills
            .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {candidate.BillId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);
        var tx = await dbContext.PaymentTransactions
            .FromSqlInterpolated($"SELECT * FROM \"PaymentTransactions\" WHERE \"PaymentTransactionId\" = {candidate.PaymentTransactionId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

        if (bill is null || tx is null || tx.Status is "Succeeded" or "CapturedUnapplied" or "Failed" or "Cancelled")
        {
            await dbTx.RollbackAsync(cancellationToken);
            return CandidateOutcome.StillPending;
        }

        // If locally Expired and no other active order exists for the bill, restore to PendingVerification so it isn't released prematurely.
        if (string.Equals(tx.Status, "Expired", StringComparison.Ordinal))
        {
            var hasOtherActive = await dbContext.PaymentTransactions
                .AsNoTracking()
                .AnyAsync(
                    p => p.BillId == bill.BillId
                        && p.PaymentTransactionId != tx.PaymentTransactionId
                        && (p.Status == "Created" || p.Status == "PendingVerification"),
                    cancellationToken);

            if (hasOtherActive)
            {
                await dbTx.RollbackAsync(cancellationToken);
                return CandidateOutcome.StillPending;
            }
        }

        tx.Status = "PendingVerification";
        tx.GatewayPaymentId ??= pendingItem.Id;
        tx.PaymentMethod ??= MapMethod(pendingItem.Method);
        tx.FailureCode = "payment_pending_capture";
        tx.FailureReason = "Payment is authorized at Razorpay and awaiting capture.";
        tx.ReconciliationNote = $"Authorized Razorpay payment {pendingItem.Id} observed at {utcNow:O}.";
        tx.ConcurrencyStamp = Guid.NewGuid();

        await dbContext.SaveChangesAsync(cancellationToken);
        await dbTx.CommitAsync(cancellationToken);
        return CandidateOutcome.StillPending;
    }

    private async Task<CandidateOutcome> FinalizeRazorpayWithoutCaptureAsync(
        CandidateTransaction candidate,
        RazorpayPaymentGateway.RazorpayOrderPaymentItem? failedItem,
        DateTime utcNow,
        CancellationToken cancellationToken)
    {
        if (candidate.ExpiresAtUtc.HasValue && candidate.ExpiresAtUtc.Value > utcNow &&
            candidate.Status is "Created" or "PendingVerification")
        {
            return CandidateOutcome.StillPending;
        }

        var correlationId = Guid.NewGuid();
        await using var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var bill = await dbContext.Bills
            .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {candidate.BillId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);
        var tx = await dbContext.PaymentTransactions
            .FromSqlInterpolated($"SELECT * FROM \"PaymentTransactions\" WHERE \"PaymentTransactionId\" = {candidate.PaymentTransactionId} FOR UPDATE")
            .FirstOrDefaultAsync(cancellationToken);

        if (bill is null || tx is null || tx.Status is "Succeeded" or "CapturedUnapplied" or "Failed" or "Cancelled")
        {
            await dbTx.RollbackAsync(cancellationToken);
            return CandidateOutcome.StillPending;
        }

        if (string.Equals(tx.Status, "Expired", StringComparison.Ordinal))
        {
            tx.ReconciliationNote = $"{ReconciledMarkerPrefix}NoCapture] Checked {utcNow:O}; no captured or pending Razorpay payment found.";
            tx.ConcurrencyStamp = Guid.NewGuid();
            await dbContext.SaveChangesAsync(cancellationToken);
            await dbTx.CommitAsync(cancellationToken);
            return CandidateOutcome.StillPending;
        }

        if (failedItem is not null && !string.IsNullOrWhiteSpace(failedItem.Id))
        {
            tx.Status = "Failed";
            tx.GatewayPaymentId ??= failedItem.Id;
            tx.PaymentMethod ??= MapMethod(failedItem.Method);
            tx.FailureCode = failedItem.ErrorCode ?? "razorpay_payment_failed";
            tx.FailureReason = failedItem.ErrorDescription ?? "Razorpay payment failed before capture.";
            tx.ReconciliationNote = $"{ReconciledMarkerPrefix}NoCapture] Confirmed failed Razorpay payment {failedItem.Id} at {utcNow:O}.";
            tx.CompletedAtUtc ??= utcNow;
            tx.ConcurrencyStamp = Guid.NewGuid();

            auditWriter.Add(new AuditEntry(
                ActorUserId: null,
                Action: "Payment.ReconcileFailed",
                Resource: $"Bill:{bill.BillId}",
                Status: "Failed",
                Details: $"Reconciliation marked Tx {tx.PaymentTransactionId} Failed ({failedItem.Id}).",
                TimestampUtc: utcNow));

            await PaymentSettlementCore.StagePaymentFailedEventIfAbsentAsync(
                dbContext,
                businessEventPublisher,
                tx,
                utcNow,
                correlationId,
                cancellationToken);

            await dbContext.SaveChangesAsync(cancellationToken);
            await dbTx.CommitAsync(cancellationToken);
            return CandidateOutcome.Failed;
        }

        tx.Status = "Expired";
        tx.FailureCode ??= "order_expired";
        tx.FailureReason ??= "Razorpay payment order expired with no captured payment.";
        tx.ReconciliationNote = $"{ReconciledMarkerPrefix}NoCapture] Expired at {utcNow:O}; no captured payment found on order {tx.GatewayOrderId}.";
        tx.CompletedAtUtc ??= utcNow;
        tx.ConcurrencyStamp = Guid.NewGuid();

        auditWriter.Add(new AuditEntry(
            ActorUserId: null,
            Action: "Payment.ReconcileExpired",
            Resource: $"Bill:{bill.BillId}",
            Status: "Expired",
            Details: $"Reconciliation expired Razorpay order {tx.GatewayOrderId} (Tx {tx.PaymentTransactionId}) with no capture.",
            TimestampUtc: utcNow));

        await dbContext.SaveChangesAsync(cancellationToken);
        await dbTx.CommitAsync(cancellationToken);
        return CandidateOutcome.Expired;
    }

    private async Task<RazorpayPaymentGateway.RazorpayOrderPaymentsResult> FetchOrderPaymentsWithRetryAsync(
        string gatewayOrderId,
        CancellationToken cancellationToken)
    {
        var maxAttempts = 1 + Math.Clamp(_options.ProviderRetryCount, 0, 5);
        RazorpayPaymentGateway.RazorpayOrderPaymentsResult? lastResult = null;

        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            lastResult = await razorpayGateway.FetchOrderPaymentsWithStatusAsync(gatewayOrderId, cancellationToken);
            if (lastResult.Succeeded || !lastResult.IsTransientFailure || attempt == maxAttempts)
            {
                return lastResult;
            }

            if (_options.ProviderRetryDelayMs > 0)
            {
                await Task.Delay(_options.ProviderRetryDelayMs * attempt, cancellationToken);
            }
        }

        return lastResult!;
    }

    private static string? MapMethod(string? razorpayMethod)
        => string.IsNullOrWhiteSpace(razorpayMethod)
            ? null
            : razorpayMethod.Trim().ToLowerInvariant() switch
            {
                "upi" => "UPI",
                "card" => "Card",
                "netbanking" => "NetBanking",
                _ => razorpayMethod.Trim()
            };

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
        => ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation;

    private sealed record CandidateTransaction(
        long PaymentTransactionId,
        int BillId,
        string Provider,
        string Status,
        string? GatewayOrderId,
        DateTime? ExpiresAtUtc);

    private enum CandidateOutcome
    {
        StillPending = 0,
        Settled = 1,
        CapturedUnapplied = 2,
        Expired = 3,
        Failed = 4
    }
}
