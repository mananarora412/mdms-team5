using MDMS.Application.Billing;
using MDMS.Application.Events;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Application.Payments;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Shared atomic payment settlement, failure-event, and reconciliation state helpers
/// used by both PaymentService and PaymentReconciliationService (M07.1–M07.3).
/// </summary>
internal static class PaymentSettlementCore
{
    public static async Task SettleSuccessfulPaymentInActiveTransactionAsync(
        MdmsDbContext dbContext,
        IAuditWriter auditWriter,
        IBusinessEventPublisher businessEventPublisher,
        PaymentTransaction tx,
        Bill bill,
        int meterZoneId,
        int? actorUserId,
        string? paymentMethod,
        string gatewayPaymentId,
        string? gatewaySignature,
        TimeZoneInfo businessTimeZone,
        DateTime utcNow,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        if (tx.UserId != bill.UserId)
        {
            throw new ForbiddenAccessException("Payment transaction does not belong to the bill owner.");
        }

        if (string.Equals(bill.Status, "Paid", StringComparison.Ordinal))
        {
            throw PaymentOperationException.Conflict("bill_already_paid", "Bill has already been paid.");
        }

        if (bill.Status is not ("Pending" or "Overdue"))
        {
            throw PaymentOperationException.Conflict(
                "bill_not_payable",
                $"Bill status '{bill.Status}' is not eligible for settlement.");
        }

        var expectedCurrency = CurrencyMinorUnitHelper.NormalizeSupportedCurrency(bill.Currency);
        var expectedMinorUnits = CurrencyMinorUnitHelper.ToMinorUnits(bill.TotalAmount, expectedCurrency);

        if (tx.ReservedAmount != bill.TotalAmount ||
            tx.Amount != bill.TotalAmount ||
            tx.AmountMinorUnits != expectedMinorUnits ||
            !string.Equals(tx.Currency, expectedCurrency, StringComparison.Ordinal))
        {
            throw PaymentOperationException.Conflict(
                "bill_amount_updated",
                "Reserved payment amount or currency does not match the current persisted bill.");
        }

        var hasOtherSucceededPayment = await dbContext.PaymentTransactions
            .AsNoTracking()
            .AnyAsync(
                p => p.BillId == bill.BillId
                    && p.PaymentTransactionId != tx.PaymentTransactionId
                    && p.Status == "Succeeded",
                cancellationToken);

        if (hasOtherSucceededPayment)
        {
            throw PaymentOperationException.Conflict("bill_already_paid", "A succeeded payment already exists for this bill.");
        }

        var receiptNumber = $"RCP-{utcNow:yyyy}-{tx.PaymentTransactionId:D6}";

        tx.Status = "Succeeded";
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            tx.PaymentMethod = paymentMethod;
        }
        tx.GatewayPaymentId = gatewayPaymentId;
        tx.GatewaySignature = gatewaySignature;
        tx.ReceiptNumber = receiptNumber;
        tx.VerifiedAtUtc = utcNow;
        tx.CompletedAtUtc = utcNow;
        tx.FailureCode = null;
        tx.FailureReason = null;
        tx.ConcurrencyStamp = Guid.NewGuid();

        bill.Status = "Paid";
        bill.PaidOn = BillingPeriodHelper.ToBusinessDate(utcNow, businessTimeZone);
        bill.ConcurrencyStamp = Guid.NewGuid();

        auditWriter.Add(new AuditEntry(
            ActorUserId: actorUserId,
            Action: "Payment.Settled",
            Resource: $"Bill:{bill.BillId}",
            Status: "Success",
            Details: $"Settled {tx.Provider} payment {tx.PaymentTransactionId} ({receiptNumber}) for {bill.Currency} {bill.TotalAmount:0.00}",
            TimestampUtc: utcNow));

        var completedEventId = $"payment-completed:{bill.BillId}";
        var eventAlreadyExists = await dbContext.BusinessEvents
            .AsNoTracking()
            .AnyAsync(e => e.EventId == completedEventId, cancellationToken);

        if (!eventAlreadyExists)
        {
            businessEventPublisher.Stage(new BusinessEventEnvelope<PaymentCompletedPayload>(
                EventId: completedEventId,
                EventType: "PaymentCompleted",
                SchemaVersion: 1,
                OccurredAtUtc: utcNow,
                CorrelationId: correlationId,
                Payload: new PaymentCompletedPayload(
                    PaymentTransactionId: tx.PaymentTransactionId,
                    BillId: bill.BillId,
                    MeterId: bill.MeterId,
                    UserId: bill.UserId,
                    ZoneId: meterZoneId,
                    Amount: tx.Amount,
                    Currency: tx.Currency,
                    Provider: tx.Provider,
                    ReceiptNumber: tx.ReceiptNumber,
                    CompletedAtUtc: utcNow)));
        }
    }

    public static void MarkCapturedUnapplied(
        PaymentTransaction reservation,
        string gatewayPaymentId,
        string? gatewaySignature,
        string? paymentMethod,
        string conflictCode,
        string conflictReason,
        DateTime utcNow)
    {
        reservation.Status = "CapturedUnapplied";
        if (!string.IsNullOrWhiteSpace(paymentMethod))
        {
            reservation.PaymentMethod = paymentMethod;
        }
        reservation.GatewayPaymentId = gatewayPaymentId;
        if (!string.IsNullOrWhiteSpace(gatewaySignature))
        {
            reservation.GatewaySignature = gatewaySignature;
        }
        reservation.VerifiedAtUtc ??= utcNow;
        reservation.FailureCode = conflictCode;
        reservation.FailureReason = conflictReason;
        reservation.ReconciliationNote = $"External Razorpay capture {gatewayPaymentId} verified at {utcNow:O} but not applied to bill ({conflictCode}).";
        reservation.ConcurrencyStamp = Guid.NewGuid();
    }

    public static async Task StagePaymentFailedEventIfAbsentAsync(
        MdmsDbContext dbContext,
        IBusinessEventPublisher businessEventPublisher,
        PaymentTransaction tx,
        DateTime utcNow,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        var eventId = $"payment-failed:{tx.PaymentTransactionId}";
        var exists = await dbContext.BusinessEvents
            .AsNoTracking()
            .AnyAsync(e => e.EventId == eventId, cancellationToken);

        if (exists)
        {
            return;
        }

        businessEventPublisher.Stage(new BusinessEventEnvelope<PaymentFailedPayload>(
            EventId: eventId,
            EventType: "PaymentFailed",
            SchemaVersion: 1,
            OccurredAtUtc: utcNow,
            CorrelationId: correlationId,
            Payload: new PaymentFailedPayload(
                PaymentTransactionId: tx.PaymentTransactionId,
                BillId: tx.BillId,
                UserId: tx.UserId,
                Amount: tx.Amount,
                Currency: tx.Currency,
                Provider: tx.Provider,
                FailureReason: tx.FailureReason,
                OccurredAtUtc: utcNow)));
    }

    public static async Task PublishRealtimeInvalidationBestEffortAsync(
        IRealtimeNotifier? realtimeNotifier,
        ILogger logger,
        string eventType,
        int userId,
        int billId,
        DateTime utcNow,
        Guid correlationId)
    {
        if (realtimeNotifier is null)
        {
            return;
        }

        try
        {
            await realtimeNotifier.PublishInvalidationAsync(
                new RealtimeInvalidationEvent(
                    EventType: eventType,
                    ScopeType: "User",
                    ScopeId: userId,
                    EntityId: billId,
                    OccurredAtUtc: utcNow,
                    CorrelationId: correlationId),
                CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Best-effort realtime invalidation failed for {EventType} on Bill {BillId}.", eventType, billId);
        }
    }
}
