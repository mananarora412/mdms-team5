using MDMS.Application.Billing;
using MDMS.Application.Configuration;
using MDMS.Application.DTOs;
using MDMS.Application.Events;
using MDMS.Application.Exceptions;
using MDMS.Application.Interfaces;
using MDMS.Application.Payments;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Npgsql;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Shared payment orchestration service handling eligibility, checkout reservations,
/// idempotency, mock execution, and atomic bill settlement (M07.1 — Manan).
/// </summary>
public sealed class PaymentService(
    MdmsDbContext dbContext,
    IEnumerable<IPaymentGateway> paymentGateways,
    IBillingService billingService,
    ITariffSnapshotProvider snapshotProvider,
    IAuditWriter auditWriter,
    IBusinessEventPublisher businessEventPublisher,
    TimeProvider timeProvider,
    IOptions<PaymentOptions> paymentOptions,
    IOptions<RazorpayOptions> razorpayOptions,
    ILogger<PaymentService> logger,
    IHostEnvironment? hostEnvironment = null,
    IRealtimeNotifier? realtimeNotifier = null) : IPaymentService
{
    private enum MockOutcome
    {
        Success = 0,
        Failed = 1,
        Cancelled = 2
    }

    private static readonly Dictionary<string, string> AllowedPaymentMethods = new(StringComparer.OrdinalIgnoreCase)
    {
        ["UPI"] = "UPI",
        ["Card"] = "Card",
        ["NetBanking"] = "NetBanking",
        ["Simulated"] = "Simulated"
    };

    private readonly PaymentOptions _options = paymentOptions.Value;
    private readonly RazorpayOptions _razorpayOptions = razorpayOptions.Value;

    public async Task<PaymentOrderResponseDto> CreateOrderAsync(
        int billId,
        int actorUserId,
        CreatePaymentOrderRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (billId <= 0)
        {
            throw PaymentOperationException.Validation("billId", "Bill ID must be a positive integer.", "invalid_bill_id");
        }

        if (actorUserId <= 0)
        {
            throw new ForbiddenAccessException("Authenticated consumer identity is required.");
        }

        var normalizedProvider = NormalizeAndValidateProvider(request.Provider);
        var normalizedMethod = NormalizeAndValidatePaymentMethod(request.PaymentMethod);
        var normalizedIdempotencyKey = NormalizeAndValidateIdempotencyKey(request.IdempotencyKey);

        EnsureProviderEnabled(normalizedProvider);
        var gateway = ResolveGateway(normalizedProvider);

        // Coordinate with M06 overdue processing if the bill is Pending and past its due date.
        await CoordinateOverdueIfApplicableAsync(billId, cancellationToken);

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        PaymentTransaction reservation;
        bool needsGatewayOrderCreation;

        await using (var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                var bill = await dbContext.Bills
                    .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {billId} FOR UPDATE")
                    .FirstOrDefaultAsync(cancellationToken);

                if (bill is null)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.NotFound("bill_not_found", $"Bill {billId} was not found.");
                }

                if (bill.UserId != actorUserId)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw new ForbiddenAccessException("You do not have permission to initiate payment for this bill.");
                }

                await ValidateBillPayableAsync(bill, cancellationToken);

                var normalizedCurrency = CurrencyMinorUnitHelper.NormalizeSupportedCurrency(bill.Currency);
                var amountMinorUnits = CurrencyMinorUnitHelper.ToMinorUnits(bill.TotalAmount, normalizedCurrency);

                var existingByKey = await dbContext.PaymentTransactions
                    .FromSqlInterpolated(
                        $"""
                        SELECT * FROM "PaymentTransactions"
                        WHERE "BillId" = {bill.BillId} AND "IdempotencyKey" = {normalizedIdempotencyKey}
                        FOR UPDATE
                        """)
                    .FirstOrDefaultAsync(cancellationToken);

                if (existingByKey is not null)
                {
                    if (!string.Equals(existingByKey.Provider, normalizedProvider, StringComparison.Ordinal) ||
                        !string.Equals(existingByKey.PaymentMethod, normalizedMethod, StringComparison.Ordinal))
                    {
                        await dbTx.RollbackAsync(cancellationToken);
                        dbContext.ChangeTracker.Clear();
                        throw PaymentOperationException.Conflict(
                            "idempotency_key_conflict",
                            "Idempotency key was already used for this bill with a different provider or payment method.");
                    }

                    if (existingByKey.Status is "Created" or "PendingVerification")
                    {
                        if (IsReservationStale(existingByKey, bill, utcNow))
                        {
                            MarkReservationExpired(
                                existingByKey,
                                existingByKey.ReservedAmount != bill.TotalAmount || existingByKey.Amount != bill.TotalAmount,
                                utcNow);
                            await dbContext.SaveChangesAsync(cancellationToken);
                            await dbTx.CommitAsync(cancellationToken);
                            dbContext.ChangeTracker.Clear();

                            throw PaymentOperationException.Conflict(
                                "payment_order_expired",
                                "This payment order has expired or the bill amount changed. Start a new checkout with a new idempotency key.");
                        }

                        if (!string.IsNullOrWhiteSpace(existingByKey.GatewayOrderId))
                        {
                            await dbTx.RollbackAsync(cancellationToken);
                            dbContext.ChangeTracker.Clear();
                            return ToOrderResponseDto(existingByKey);
                        }

                        reservation = existingByKey;
                        needsGatewayOrderCreation = true;
                        await dbTx.CommitAsync(cancellationToken);
                        dbContext.ChangeTracker.Clear();
                    }
                    else if (string.Equals(existingByKey.Status, "Succeeded", StringComparison.Ordinal))
                    {
                        await dbTx.RollbackAsync(cancellationToken);
                        dbContext.ChangeTracker.Clear();
                        throw PaymentOperationException.Conflict("bill_already_paid", "This bill has already been paid.");
                    }
                    else
                    {
                        await dbTx.RollbackAsync(cancellationToken);
                        dbContext.ChangeTracker.Clear();
                        throw PaymentOperationException.Conflict(
                            "idempotency_key_already_used",
                            $"Idempotency key belongs to a '{existingByKey.Status}' payment transaction. Use a new idempotency key to retry.");
                    }
                }
                else
                {
                    var activeReservations = await dbContext.PaymentTransactions
                        .FromSqlInterpolated(
                            $"""
                            SELECT * FROM "PaymentTransactions"
                            WHERE "BillId" = {bill.BillId} AND "Status" IN ('Created', 'PendingVerification')
                            FOR UPDATE
                            """)
                        .ToListAsync(cancellationToken);

                    var hasNonExpiredActive = false;
                    foreach (var active in activeReservations)
                    {
                        if (IsReservationStale(active, bill, utcNow))
                        {
                            MarkReservationExpired(
                                active,
                                active.ReservedAmount != bill.TotalAmount || active.Amount != bill.TotalAmount,
                                utcNow);
                        }
                        else
                        {
                            hasNonExpiredActive = true;
                        }
                    }

                    if (hasNonExpiredActive)
                    {
                        await dbTx.RollbackAsync(cancellationToken);
                        dbContext.ChangeTracker.Clear();
                        throw PaymentOperationException.Conflict(
                            "active_checkout_exists",
                            "An active payment order already exists for this bill. Complete it or wait for it to expire before starting a new checkout.");
                    }

                    if (activeReservations.Count > 0)
                    {
                        await dbContext.SaveChangesAsync(cancellationToken);
                    }

                    reservation = new PaymentTransaction
                    {
                        BillId = bill.BillId,
                        UserId = actorUserId,
                        Provider = normalizedProvider,
                        PaymentMethod = normalizedMethod,
                        Amount = bill.TotalAmount,
                        AmountMinorUnits = amountMinorUnits,
                        ReservedAmount = bill.TotalAmount,
                        Currency = normalizedCurrency,
                        Status = "Created",
                        IdempotencyKey = normalizedIdempotencyKey,
                        CreatedAtUtc = utcNow,
                        ExpiresAtUtc = utcNow.AddMinutes(_options.OrderExpiryMinutes),
                        ConcurrencyStamp = Guid.NewGuid()
                    };

                    dbContext.PaymentTransactions.Add(reservation);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    needsGatewayOrderCreation = true;
                }
            }
            catch (OperationCanceledException)
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw;
            }
            catch (PaymentOperationException)
            {
                throw;
            }
            catch (ForbiddenAccessException)
            {
                throw;
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex, out var constraintName))
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw MapUniqueConstraintToException(constraintName, ex);
            }
        }

        if (!needsGatewayOrderCreation)
        {
            return ToOrderResponseDto(reservation);
        }

        // Phase 2: Execute provider order creation OUTSIDE any database transaction.
        var gatewayResult = await gateway.CreateOrderAsync(
            billId,
            reservation.AmountMinorUnits,
            reservation.Currency,
            normalizedIdempotencyKey,
            cancellationToken);

        var postGatewayUtc = timeProvider.GetUtcNow().UtcDateTime;

        var trackedReservation = await dbContext.PaymentTransactions
            .FirstOrDefaultAsync(p => p.PaymentTransactionId == reservation.PaymentTransactionId, cancellationToken);

        if (trackedReservation is null)
        {
            throw PaymentOperationException.NotFound(
                "payment_transaction_not_found",
                "Payment reservation could not be reloaded after gateway order creation.");
        }

        if (gatewayResult.Succeeded && !string.IsNullOrWhiteSpace(gatewayResult.GatewayOrderId))
        {
            if (trackedReservation.Status is not ("Created" or "PendingVerification"))
            {
                throw PaymentOperationException.Conflict(
                    "payment_reservation_invalid_state",
                    $"Payment reservation transitioned to '{trackedReservation.Status}' before order completion.");
            }

            trackedReservation.GatewayOrderId = gatewayResult.GatewayOrderId.Trim();
            trackedReservation.ConcurrencyStamp = Guid.NewGuid();

            auditWriter.Add(new AuditEntry(
                ActorUserId: actorUserId,
                Action: "Payment.CreateOrder",
                Resource: $"Bill:{billId}",
                Status: "Success",
                Details: $"Created {normalizedProvider} order {trackedReservation.GatewayOrderId} (Tx {trackedReservation.PaymentTransactionId}) for {trackedReservation.Currency} {trackedReservation.ReservedAmount:0.00}",
                TimestampUtc: postGatewayUtc));

            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();
            return ToOrderResponseDto(trackedReservation);
        }

        var failureReason = SanitizeFailureReason(
            gatewayResult.ErrorMessage,
            gatewayResult.IsAmbiguous
                ? "Payment gateway order creation outcome is uncertain."
                : "Payment gateway failed to create payment order.");
        var failureCode = Truncate(gatewayResult.ErrorCode, 100) ?? "gateway_order_failed";

        if (gatewayResult.IsAmbiguous)
        {
            trackedReservation.Status = "PendingVerification";
            trackedReservation.FailureCode = failureCode;
            trackedReservation.FailureReason = failureReason;
            trackedReservation.ReconciliationNote = $"Ambiguous {normalizedProvider} order creation at {postGatewayUtc:O}; requires verification or expiry.";
            trackedReservation.ConcurrencyStamp = Guid.NewGuid();

            auditWriter.Add(new AuditEntry(
                ActorUserId: actorUserId,
                Action: "Payment.CreateOrder",
                Resource: $"Bill:{billId}",
                Status: "Uncertain",
                Details: $"Ambiguous {normalizedProvider} order outcome for Bill {billId} (Tx {trackedReservation.PaymentTransactionId}): {failureCode}",
                TimestampUtc: postGatewayUtc));

            await dbContext.SaveChangesAsync(cancellationToken);
            dbContext.ChangeTracker.Clear();

            throw PaymentOperationException.GatewayError(502, failureCode, failureReason);
        }

        trackedReservation.Status = "Failed";
        trackedReservation.FailureCode = failureCode;
        trackedReservation.FailureReason = failureReason;
        trackedReservation.CompletedAtUtc = postGatewayUtc;
        trackedReservation.ConcurrencyStamp = Guid.NewGuid();

        auditWriter.Add(new AuditEntry(
            ActorUserId: actorUserId,
            Action: "Payment.CreateOrder",
            Resource: $"Bill:{billId}",
            Status: "Failed",
            Details: $"Failed to create {normalizedProvider} order for Bill {billId}: {failureCode}",
            TimestampUtc: postGatewayUtc));

        await StagePaymentFailedEventIfAbsentAsync(trackedReservation, postGatewayUtc, Guid.NewGuid(), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        throw PaymentOperationException.GatewayError(502, failureCode, failureReason);
    }

    public async Task<PaymentResultDto> ExecuteMockAsync(
        int billId,
        int actorUserId,
        ExecuteMockPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (billId <= 0)
        {
            throw PaymentOperationException.Validation("billId", "Bill ID must be a positive integer.", "invalid_bill_id");
        }

        if (request.PaymentTransactionId <= 0)
        {
            throw PaymentOperationException.Validation(
                nameof(request.PaymentTransactionId),
                "PaymentTransactionId must be a positive integer.",
                "invalid_payment_transaction_id");
        }

        if (actorUserId <= 0)
        {
            throw new ForbiddenAccessException("Authenticated consumer identity is required.");
        }

        var normalizedMethod = NormalizeAndValidatePaymentMethod(request.PaymentMethod);
        var outcome = ParseMockOutcome(request.SimulateOutcome);
        EnsureProviderEnabled(MockPaymentGateway.Provider);

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var correlationId = Guid.NewGuid();
        int? settledUserId = null;
        int? settledBillId = null;
        PaymentResultDto resultDto;

        await using (var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                var tx = await dbContext.PaymentTransactions
                    .FromSqlInterpolated(
                        $"""
                        SELECT * FROM "PaymentTransactions"
                        WHERE "PaymentTransactionId" = {request.PaymentTransactionId}
                        FOR UPDATE
                        """)
                    .FirstOrDefaultAsync(cancellationToken);

                if (tx is null || tx.BillId != billId)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.NotFound(
                        "payment_transaction_not_found",
                        $"Payment transaction {request.PaymentTransactionId} for bill {billId} was not found.");
                }

                var bill = await dbContext.Bills
                    .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {billId} FOR UPDATE")
                    .FirstOrDefaultAsync(cancellationToken);

                if (bill is null)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.NotFound("bill_not_found", $"Bill {billId} was not found.");
                }

                if (bill.UserId != actorUserId || tx.UserId != actorUserId)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw new ForbiddenAccessException("You do not have permission to execute this payment transaction.");
                }

                if (!string.Equals(tx.Provider, MockPaymentGateway.Provider, StringComparison.Ordinal))
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.Conflict(
                        "invalid_payment_provider",
                        $"Payment transaction {tx.PaymentTransactionId} uses provider '{tx.Provider}', not 'Mock'.");
                }

                // Idempotent replay for an already-succeeded payment transaction.
                if (string.Equals(tx.Status, "Succeeded", StringComparison.Ordinal))
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    return ToResultDto(tx);
                }

                if (tx.Status is "Failed" or "Cancelled" or "Expired" or "CapturedUnapplied")
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.Conflict(
                        "payment_transaction_terminal",
                        $"Payment transaction {tx.PaymentTransactionId} is already in terminal state '{tx.Status}'. Create a new payment order to retry.");
                }

                if (tx.ExpiresAtUtc.HasValue && tx.ExpiresAtUtc.Value <= utcNow)
                {
                    MarkReservationExpired(tx, amountChanged: false, utcNow);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();

                    throw PaymentOperationException.Conflict(
                        "payment_order_expired",
                        "Payment order has expired. Create a new payment order to continue.");
                }

                if (string.IsNullOrWhiteSpace(tx.GatewayOrderId))
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.Conflict(
                        "payment_order_incomplete",
                        "Payment order is incomplete and cannot be executed.");
                }

                if (string.Equals(bill.Status, "Paid", StringComparison.Ordinal))
                {
                    tx.Status = "Failed";
                    tx.FailureCode = "bill_already_paid";
                    tx.FailureReason = "Bill has already been paid.";
                    tx.CompletedAtUtc = utcNow;
                    tx.ConcurrencyStamp = Guid.NewGuid();

                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();

                    throw PaymentOperationException.Conflict("bill_already_paid", "This bill has already been paid.");
                }

                if (tx.ReservedAmount != bill.TotalAmount ||
                    tx.Amount != bill.TotalAmount ||
                    !string.Equals(tx.Currency, CurrencyMinorUnitHelper.NormalizeSupportedCurrency(bill.Currency), StringComparison.Ordinal))
                {
                    MarkReservationExpired(tx, amountChanged: true, utcNow);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();

                    throw PaymentOperationException.Conflict(
                        "bill_amount_updated",
                        "Bill payable amount changed since order creation. Create a new payment order.");
                }

                if (outcome is MockOutcome.Failed or MockOutcome.Cancelled)
                {
                    var isCancelled = outcome == MockOutcome.Cancelled;
                    tx.PaymentMethod = normalizedMethod;
                    tx.Status = isCancelled ? "Cancelled" : "Failed";
                    tx.FailureCode = isCancelled ? "mock_cancelled" : "mock_failed";
                    tx.FailureReason = isCancelled
                        ? "Payment was cancelled by the user (Mock)."
                        : "Simulated payment failure (Mock).";
                    tx.CompletedAtUtc = utcNow;
                    tx.ConcurrencyStamp = Guid.NewGuid();

                    auditWriter.Add(new AuditEntry(
                        ActorUserId: actorUserId,
                        Action: isCancelled ? "Payment.MockCancelled" : "Payment.MockFailed",
                        Resource: $"Bill:{bill.BillId}",
                        Status: tx.Status,
                        Details: $"Mock payment {tx.PaymentTransactionId} ({tx.GatewayOrderId}) ended with {tx.Status}.",
                        TimestampUtc: utcNow));

                    await StagePaymentFailedEventIfAbsentAsync(tx, utcNow, correlationId, cancellationToken);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);

                    resultDto = ToResultDto(tx);
                    dbContext.ChangeTracker.Clear();
                    return resultDto;
                }

                var mockPaymentId = MockPaymentGateway.GenerateMockPaymentId(tx.PaymentTransactionId);
                var meterZoneId = await dbContext.Meters
                    .AsNoTracking()
                    .Where(m => m.MeterId == bill.MeterId)
                    .Select(m => m.ZoneId)
                    .FirstAsync(cancellationToken);

                var (_, _, timeZoneId) = await snapshotProvider.GetActiveBillingContextAsync(cancellationToken);
                var businessTimeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(timeZoneId);

                await SettleSuccessfulPaymentInActiveTransactionAsync(
                    tx: tx,
                    bill: bill,
                    meterZoneId: meterZoneId,
                    actorUserId: actorUserId,
                    paymentMethod: normalizedMethod,
                    gatewayPaymentId: mockPaymentId,
                    gatewaySignature: null,
                    businessTimeZone: businessTimeZone,
                    utcNow: utcNow,
                    correlationId: correlationId,
                    cancellationToken: cancellationToken);

                await dbContext.SaveChangesAsync(cancellationToken);
                await dbTx.CommitAsync(cancellationToken);

                settledUserId = bill.UserId;
                settledBillId = bill.BillId;
                resultDto = ToResultDto(tx);
                dbContext.ChangeTracker.Clear();
            }
            catch (OperationCanceledException)
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw;
            }
            catch (PaymentOperationException)
            {
                throw;
            }
            catch (ForbiddenAccessException)
            {
                throw;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw new ConcurrencyConflictException(
                    "The bill or payment transaction was modified concurrently. Reload and try again.",
                    ex);
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex, out var constraintName))
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw MapUniqueConstraintToException(constraintName, ex);
            }
        }

        if (settledUserId.HasValue && settledBillId.HasValue)
        {
            await PublishRealtimeInvalidationBestEffortAsync(
                "PaymentCompleted",
                settledUserId.Value,
                settledBillId.Value,
                utcNow,
                correlationId);
        }

        return resultDto;
    }

    public async Task<PaymentResultDto> VerifyRazorpayAsync(
        int actorUserId,
        VerifyRazorpayPaymentRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (actorUserId <= 0)
        {
            throw new ForbiddenAccessException("Authenticated consumer identity is required.");
        }

        if (request.PaymentTransactionId <= 0)
        {
            throw PaymentOperationException.Validation(
                nameof(request.PaymentTransactionId),
                "PaymentTransactionId must be a positive integer.",
                "invalid_payment_transaction_id");
        }

        var trimmedOrderId = request.RazorpayOrderId?.Trim();
        var trimmedPaymentId = request.RazorpayPaymentId?.Trim();
        var trimmedSignature = request.RazorpaySignature?.Trim();

        if (string.IsNullOrWhiteSpace(trimmedOrderId))
        {
            throw PaymentOperationException.Validation(
                nameof(request.RazorpayOrderId),
                "RazorpayOrderId is required.",
                "invalid_razorpay_order_id");
        }

        if (string.IsNullOrWhiteSpace(trimmedPaymentId))
        {
            throw PaymentOperationException.Validation(
                nameof(request.RazorpayPaymentId),
                "RazorpayPaymentId is required.",
                "invalid_razorpay_payment_id");
        }

        if (string.IsNullOrWhiteSpace(trimmedSignature))
        {
            throw PaymentOperationException.Validation(
                nameof(request.RazorpaySignature),
                "RazorpaySignature is required.",
                "invalid_razorpay_signature");
        }

        EnsureProviderEnabled(RazorpayPaymentGateway.Provider);
        var gateway = ResolveGateway(RazorpayPaymentGateway.Provider);

        var precheckTx = await dbContext.PaymentTransactions
            .AsNoTracking()
            .FirstOrDefaultAsync(p => p.PaymentTransactionId == request.PaymentTransactionId, cancellationToken);

        if (precheckTx is null)
        {
            throw PaymentOperationException.NotFound(
                "payment_transaction_not_found",
                $"Payment transaction {request.PaymentTransactionId} was not found.");
        }

        if (precheckTx.UserId != actorUserId)
        {
            throw new ForbiddenAccessException("You do not have permission to verify this payment transaction.");
        }

        if (!string.Equals(precheckTx.Provider, RazorpayPaymentGateway.Provider, StringComparison.Ordinal))
        {
            throw PaymentOperationException.Conflict(
                "invalid_payment_provider",
                $"Payment transaction {precheckTx.PaymentTransactionId} uses provider '{precheckTx.Provider}', not 'Razorpay'.");
        }

        if (precheckTx.Status is "Succeeded" or "CapturedUnapplied")
        {
            return ToResultDto(precheckTx);
        }

        if (precheckTx.Status is "Failed" or "Cancelled")
        {
            throw PaymentOperationException.Conflict(
                "payment_transaction_terminal",
                $"Payment transaction {precheckTx.PaymentTransactionId} is already in terminal state '{precheckTx.Status}'.");
        }

        if (string.IsNullOrWhiteSpace(precheckTx.GatewayOrderId) ||
            !string.Equals(precheckTx.GatewayOrderId, trimmedOrderId, StringComparison.Ordinal))
        {
            await auditWriter.WriteIndependentAsync(
                new AuditEntry(
                    ActorUserId: actorUserId,
                    Action: "Payment.VerifyFailed",
                    Resource: $"Bill:{precheckTx.BillId}",
                    Status: "Failed",
                    Details: $"Razorpay order ID mismatch for Tx {precheckTx.PaymentTransactionId}.",
                    TimestampUtc: timeProvider.GetUtcNow().UtcDateTime),
                cancellationToken);

            throw PaymentOperationException.Conflict(
                "razorpay_order_mismatch",
                "Provided RazorpayOrderId does not match the reserved order for this transaction.");
        }

        // Verify signature and fetch authoritative payment state from Razorpay OUTSIDE any DB transaction.
        var verification = await gateway.VerifyPaymentAsync(
            precheckTx.GatewayOrderId,
            trimmedPaymentId,
            trimmedSignature,
            precheckTx.AmountMinorUnits,
            precheckTx.Currency,
            cancellationToken);

        var utcNow = timeProvider.GetUtcNow().UtcDateTime;
        var correlationId = Guid.NewGuid();
        int? settledUserId = null;
        int? settledBillId = null;
        PaymentResultDto resultDto;

        await using (var dbTx = await dbContext.Database.BeginTransactionAsync(cancellationToken))
        {
            try
            {
                var tx = await dbContext.PaymentTransactions
                    .FromSqlInterpolated(
                        $"""
                        SELECT * FROM "PaymentTransactions"
                        WHERE "PaymentTransactionId" = {request.PaymentTransactionId}
                        FOR UPDATE
                        """)
                    .FirstOrDefaultAsync(cancellationToken);

                if (tx is null)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.NotFound(
                        "payment_transaction_not_found",
                        $"Payment transaction {request.PaymentTransactionId} was not found.");
                }

                var bill = await dbContext.Bills
                    .FromSqlInterpolated($"SELECT * FROM \"Bills\" WHERE \"BillId\" = {tx.BillId} FOR UPDATE")
                    .FirstOrDefaultAsync(cancellationToken);

                if (bill is null)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw PaymentOperationException.NotFound("bill_not_found", $"Bill {tx.BillId} was not found.");
                }

                if (bill.UserId != actorUserId || tx.UserId != actorUserId)
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    throw new ForbiddenAccessException("You do not have permission to verify this payment transaction.");
                }

                if (tx.Status is "Succeeded" or "CapturedUnapplied")
                {
                    await dbTx.RollbackAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();
                    return ToResultDto(tx);
                }

                if (!verification.IsSignatureValid)
                {
                    auditWriter.Add(new AuditEntry(
                        ActorUserId: actorUserId,
                        Action: "Payment.VerifyFailed",
                        Resource: $"Bill:{bill.BillId}",
                        Status: "Failed",
                        Details: $"Invalid Razorpay signature for Tx {tx.PaymentTransactionId} ({tx.GatewayOrderId}).",
                        TimestampUtc: utcNow));

                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    dbContext.ChangeTracker.Clear();

                    throw PaymentOperationException.Validation(
                        nameof(request.RazorpaySignature),
                        verification.ErrorMessage ?? "Razorpay payment signature verification failed.",
                        verification.ErrorCode ?? "invalid_razorpay_signature");
                }

                if (verification.IsTransientFailure)
                {
                    if (tx.Status == "Created")
                    {
                        tx.Status = "PendingVerification";
                    }

                    tx.GatewayPaymentId ??= trimmedPaymentId;
                    tx.GatewaySignature ??= trimmedSignature;
                    tx.FailureCode = Truncate(verification.ErrorCode, 100) ?? "razorpay_verification_unavailable";
                    tx.FailureReason = SanitizeFailureReason(
                        verification.ErrorMessage,
                        "Payment verification is pending due to a temporary Razorpay error.");
                    tx.ReconciliationNote = $"Transient verification failure at {utcNow:O}; requires re-verification or M07.3 reconciliation.";
                    tx.ConcurrencyStamp = Guid.NewGuid();

                    auditWriter.Add(new AuditEntry(
                        ActorUserId: actorUserId,
                        Action: "Payment.VerifyPending",
                        Resource: $"Bill:{bill.BillId}",
                        Status: "PendingVerification",
                        Details: $"Razorpay verification deferred for Tx {tx.PaymentTransactionId}: {tx.FailureCode}",
                        TimestampUtc: utcNow));

                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    resultDto = ToResultDto(tx);
                    dbContext.ChangeTracker.Clear();
                    return resultDto;
                }

                if (!verification.IsCaptured)
                {
                    if (string.Equals(verification.GatewayStatus, "authorized", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(verification.GatewayStatus, "created", StringComparison.OrdinalIgnoreCase))
                    {
                        tx.Status = "PendingVerification";
                        tx.PaymentMethod = verification.PaymentMethod ?? tx.PaymentMethod;
                        tx.GatewayPaymentId = verification.GatewayPaymentId ?? trimmedPaymentId;
                        tx.GatewaySignature = trimmedSignature;
                        tx.FailureCode = "payment_pending_capture";
                        tx.FailureReason = "Payment is authorized at Razorpay and awaiting capture.";
                        tx.ReconciliationNote = $"Razorpay payment {tx.GatewayPaymentId} was '{verification.GatewayStatus}' at {utcNow:O}.";
                        tx.ConcurrencyStamp = Guid.NewGuid();

                        auditWriter.Add(new AuditEntry(
                            ActorUserId: actorUserId,
                            Action: "Payment.VerifyPending",
                            Resource: $"Bill:{bill.BillId}",
                            Status: "PendingVerification",
                            Details: $"Razorpay payment {tx.GatewayPaymentId} is '{verification.GatewayStatus}' and pending capture.",
                            TimestampUtc: utcNow));

                        await dbContext.SaveChangesAsync(cancellationToken);
                        await dbTx.CommitAsync(cancellationToken);
                        resultDto = ToResultDto(tx);
                        dbContext.ChangeTracker.Clear();
                        return resultDto;
                    }

                    if (string.Equals(verification.ErrorCode, "razorpay_payment_mismatch", StringComparison.Ordinal))
                    {
                        tx.Status = "Failed";
                        tx.FailureCode = "razorpay_payment_mismatch";
                        tx.FailureReason = SanitizeFailureReason(
                            verification.ErrorMessage,
                            "Razorpay payment details do not match the reserved order, amount, or currency.");
                        tx.CompletedAtUtc = utcNow;
                        tx.ConcurrencyStamp = Guid.NewGuid();

                        auditWriter.Add(new AuditEntry(
                            ActorUserId: actorUserId,
                            Action: "Payment.VerifyFailed",
                            Resource: $"Bill:{bill.BillId}",
                            Status: "Failed",
                            Details: $"Razorpay payment mismatch for Tx {tx.PaymentTransactionId}.",
                            TimestampUtc: utcNow));

                        await StagePaymentFailedEventIfAbsentAsync(tx, utcNow, correlationId, cancellationToken);
                        await dbContext.SaveChangesAsync(cancellationToken);
                        await dbTx.CommitAsync(cancellationToken);
                        dbContext.ChangeTracker.Clear();

                        throw PaymentOperationException.Conflict("razorpay_payment_mismatch", tx.FailureReason!);
                    }

                    tx.Status = "Failed";
                    tx.PaymentMethod = verification.PaymentMethod ?? tx.PaymentMethod;
                    tx.GatewayPaymentId = verification.GatewayPaymentId ?? trimmedPaymentId;
                    tx.FailureCode = Truncate(verification.ErrorCode, 100) ?? "razorpay_payment_failed";
                    tx.FailureReason = SanitizeFailureReason(verification.ErrorMessage, "Razorpay payment failed.");
                    tx.CompletedAtUtc = utcNow;
                    tx.ConcurrencyStamp = Guid.NewGuid();

                    auditWriter.Add(new AuditEntry(
                        ActorUserId: actorUserId,
                        Action: "Payment.VerifyFailed",
                        Resource: $"Bill:{bill.BillId}",
                        Status: "Failed",
                        Details: $"Razorpay payment failed for Tx {tx.PaymentTransactionId}: {tx.FailureCode}",
                        TimestampUtc: utcNow));

                    await StagePaymentFailedEventIfAbsentAsync(tx, utcNow, correlationId, cancellationToken);
                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    resultDto = ToResultDto(tx);
                    dbContext.ChangeTracker.Clear();
                    return resultDto;
                }

                // External payment is verified as captured. Check whether it can be applied to the bill.
                var billExpectedMinorUnits = CurrencyMinorUnitHelper.ToMinorUnits(bill.TotalAmount, bill.Currency);
                var hasOtherSucceeded = await dbContext.PaymentTransactions
                    .AsNoTracking()
                    .AnyAsync(
                        p => p.BillId == bill.BillId
                            && p.PaymentTransactionId != tx.PaymentTransactionId
                            && p.Status == "Succeeded",
                        cancellationToken);

                var isBillPaidOrConflict = string.Equals(bill.Status, "Paid", StringComparison.Ordinal) || hasOtherSucceeded;
                var isAmountMismatch = tx.ReservedAmount != bill.TotalAmount
                    || tx.Amount != bill.TotalAmount
                    || verification.VerifiedAmountMinorUnits != billExpectedMinorUnits
                    || !string.Equals(verification.VerifiedCurrency, CurrencyMinorUnitHelper.NormalizeSupportedCurrency(bill.Currency), StringComparison.Ordinal);

                if (isBillPaidOrConflict || isAmountMismatch)
                {
                    var conflictCode = isBillPaidOrConflict ? "bill_already_paid" : "bill_amount_updated";
                    var conflictReason = isBillPaidOrConflict
                        ? "Payment was captured at Razorpay, but the bill is already Paid."
                        : "Payment was captured at Razorpay, but the bill payable amount changed before settlement.";

                    MarkCapturedUnapplied(
                        tx,
                        gatewayPaymentId: verification.GatewayPaymentId ?? trimmedPaymentId,
                        gatewaySignature: trimmedSignature,
                        paymentMethod: verification.PaymentMethod,
                        conflictCode: conflictCode,
                        conflictReason: conflictReason,
                        utcNow: utcNow);

                    auditWriter.Add(new AuditEntry(
                        ActorUserId: actorUserId,
                        Action: "Payment.CapturedUnapplied",
                        Resource: $"Bill:{bill.BillId}",
                        Status: "CapturedUnapplied",
                        Details: $"Captured Razorpay payment {tx.GatewayPaymentId} preserved as CapturedUnapplied for Tx {tx.PaymentTransactionId}: {conflictCode}",
                        TimestampUtc: utcNow));

                    await dbContext.SaveChangesAsync(cancellationToken);
                    await dbTx.CommitAsync(cancellationToken);
                    resultDto = ToResultDto(tx);
                    dbContext.ChangeTracker.Clear();
                    return resultDto;
                }

                var meterZoneId = await dbContext.Meters
                    .AsNoTracking()
                    .Where(m => m.MeterId == bill.MeterId)
                    .Select(m => m.ZoneId)
                    .FirstAsync(cancellationToken);

                var (_, _, timeZoneId) = await snapshotProvider.GetActiveBillingContextAsync(cancellationToken);
                var businessTimeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(timeZoneId);

                await SettleSuccessfulPaymentInActiveTransactionAsync(
                    tx: tx,
                    bill: bill,
                    meterZoneId: meterZoneId,
                    actorUserId: actorUserId,
                    paymentMethod: verification.PaymentMethod ?? tx.PaymentMethod,
                    gatewayPaymentId: verification.GatewayPaymentId ?? trimmedPaymentId,
                    gatewaySignature: trimmedSignature,
                    businessTimeZone: businessTimeZone,
                    utcNow: utcNow,
                    correlationId: correlationId,
                    cancellationToken: cancellationToken);

                await dbContext.SaveChangesAsync(cancellationToken);
                await dbTx.CommitAsync(cancellationToken);

                settledUserId = bill.UserId;
                settledBillId = bill.BillId;
                resultDto = ToResultDto(tx);
                dbContext.ChangeTracker.Clear();
            }
            catch (OperationCanceledException)
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw;
            }
            catch (PaymentOperationException)
            {
                throw;
            }
            catch (ForbiddenAccessException)
            {
                throw;
            }
            catch (DbUpdateConcurrencyException ex)
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw new ConcurrencyConflictException(
                    "The bill or payment transaction was modified concurrently. Reload and try again.",
                    ex);
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex, out var constraintName))
            {
                await dbTx.RollbackAsync(CancellationToken.None);
                dbContext.ChangeTracker.Clear();
                throw MapUniqueConstraintToException(constraintName, ex);
            }
        }

        if (settledUserId.HasValue && settledBillId.HasValue)
        {
            await PublishRealtimeInvalidationBestEffortAsync(
                "PaymentCompleted",
                settledUserId.Value,
                settledBillId.Value,
                utcNow,
                correlationId);
        }

        return resultDto;
    }

    public Task HandleRazorpayWebhookAsync(
        string rawBody,
        string signatureHeader,
        CancellationToken cancellationToken = default)
    {
        throw new PaymentOperationException(
            501,
            "razorpay_webhook_deferred",
            "Razorpay webhooks are deferred until deployment.",
            "Razorpay webhook handling is postponed until M14-M15 deployment.");
    }

    /// <summary>
    /// Reusable atomic settlement core shared across Mock (M07.1) and Razorpay (M07.2).
    /// Caller must hold an active PostgreSQL transaction with FOR UPDATE locks on both PaymentTransaction and Bill.
    /// </summary>
    private async Task SettleSuccessfulPaymentInActiveTransactionAsync(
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

    private async Task CoordinateOverdueIfApplicableAsync(int billId, CancellationToken cancellationToken)
    {
        var billSummary = await dbContext.Bills
            .AsNoTracking()
            .Where(b => b.BillId == billId)
            .Select(b => new { b.Status, b.DueDate, b.LateFeeAppliedAtUtc })
            .FirstOrDefaultAsync(cancellationToken);

        if (billSummary is null ||
            !string.Equals(billSummary.Status, "Pending", StringComparison.Ordinal) ||
            billSummary.LateFeeAppliedAtUtc.HasValue)
        {
            return;
        }

        var (_, _, timeZoneId) = await snapshotProvider.GetActiveBillingContextAsync(cancellationToken);
        var businessTimeZone = BillingPeriodHelper.ResolveTimeZoneOrDefault(timeZoneId);
        var currentBusinessDate = BillingPeriodHelper.ToBusinessDate(timeProvider.GetUtcNow().UtcDateTime, businessTimeZone);

        if (billSummary.DueDate < currentBusinessDate)
        {
            await billingService.ProcessOverdueBillsAsync(cancellationToken);
        }
    }

    private async Task ValidateBillPayableAsync(Bill bill, CancellationToken cancellationToken)
    {
        if (string.Equals(bill.Status, "Paid", StringComparison.Ordinal))
        {
            throw PaymentOperationException.Conflict("bill_already_paid", "This bill has already been paid.");
        }

        if (bill.Status is not ("Pending" or "Overdue"))
        {
            throw PaymentOperationException.Conflict(
                "bill_not_payable",
                $"Bill status '{bill.Status}' is not eligible for payment.");
        }

        var hasSucceededPayment = await dbContext.PaymentTransactions
            .AsNoTracking()
            .AnyAsync(p => p.BillId == bill.BillId && p.Status == "Succeeded", cancellationToken);

        if (hasSucceededPayment)
        {
            throw PaymentOperationException.Conflict("bill_already_paid", "This bill already has a succeeded payment.");
        }

        var hasCapturedUnapplied = await dbContext.PaymentTransactions
            .AsNoTracking()
            .AnyAsync(p => p.BillId == bill.BillId && p.Status == "CapturedUnapplied", cancellationToken);

        if (hasCapturedUnapplied)
        {
            throw PaymentOperationException.Conflict(
                "payment_pending_reconciliation",
                "A captured payment for this bill is pending reconciliation.");
        }
    }

    private async Task StagePaymentFailedEventIfAbsentAsync(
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

    private async Task PublishRealtimeInvalidationBestEffortAsync(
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

    private static bool IsReservationStale(PaymentTransaction reservation, Bill bill, DateTime utcNow)
        => (reservation.ExpiresAtUtc.HasValue && reservation.ExpiresAtUtc.Value <= utcNow)
            || reservation.ReservedAmount != bill.TotalAmount
            || reservation.Amount != bill.TotalAmount;

    private static void MarkReservationExpired(PaymentTransaction reservation, bool amountChanged, DateTime utcNow)
    {
        reservation.Status = "Expired";
        reservation.FailureCode = amountChanged ? "bill_amount_updated" : "order_expired";
        reservation.FailureReason = amountChanged
            ? "Bill payable amount changed; create a new payment order."
            : "Payment order expired before completion.";
        if (!string.IsNullOrWhiteSpace(reservation.GatewayOrderId))
        {
            reservation.ReconciliationNote ??=
                $"Local reservation expired at {utcNow:O}; external order {reservation.GatewayOrderId} preserved for reconciliation.";
        }
        reservation.CompletedAtUtc ??= utcNow;
        reservation.ConcurrencyStamp = Guid.NewGuid();
    }

    private static void MarkCapturedUnapplied(
        PaymentTransaction reservation,
        string gatewayPaymentId,
        string gatewaySignature,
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
        reservation.GatewaySignature = gatewaySignature;
        reservation.VerifiedAtUtc = utcNow;
        reservation.FailureCode = conflictCode;
        reservation.FailureReason = conflictReason;
        reservation.ReconciliationNote = $"External Razorpay capture {gatewayPaymentId} verified at {utcNow:O} but not applied to bill ({conflictCode}).";
        reservation.ConcurrencyStamp = Guid.NewGuid();
    }

    private static string NormalizeAndValidateProvider(string? provider)
    {
        if (string.IsNullOrWhiteSpace(provider))
        {
            throw PaymentOperationException.Validation("provider", "Payment provider is required.", "invalid_provider");
        }

        var trimmed = provider.Trim();
        if (string.Equals(trimmed, "Mock", StringComparison.OrdinalIgnoreCase))
        {
            return "Mock";
        }

        if (string.Equals(trimmed, "Razorpay", StringComparison.OrdinalIgnoreCase))
        {
            return "Razorpay";
        }

        throw PaymentOperationException.Validation(
            "provider",
            "Provider must be 'Mock' or 'Razorpay'.",
            "invalid_provider");
    }

    private static string NormalizeAndValidatePaymentMethod(string? paymentMethod)
    {
        if (string.IsNullOrWhiteSpace(paymentMethod))
        {
            throw PaymentOperationException.Validation("paymentMethod", "PaymentMethod is required.", "invalid_payment_method");
        }

        var trimmed = paymentMethod.Trim();
        if (AllowedPaymentMethods.TryGetValue(trimmed, out var canonical))
        {
            return canonical;
        }

        throw PaymentOperationException.Validation(
            "paymentMethod",
            "PaymentMethod must be one of: UPI, Card, NetBanking, Simulated.",
            "invalid_payment_method");
    }

    private static string NormalizeAndValidateIdempotencyKey(string? idempotencyKey)
    {
        if (string.IsNullOrWhiteSpace(idempotencyKey))
        {
            throw PaymentOperationException.Validation("idempotencyKey", "IdempotencyKey is required.", "invalid_idempotency_key");
        }

        var trimmed = idempotencyKey.Trim();
        if (trimmed.Length is < 8 or > 100)
        {
            throw PaymentOperationException.Validation(
                "idempotencyKey",
                "IdempotencyKey must be between 8 and 100 characters.",
                "invalid_idempotency_key");
        }

        return trimmed;
    }

    private static MockOutcome ParseMockOutcome(string? simulateOutcome)
    {
        if (string.IsNullOrWhiteSpace(simulateOutcome))
        {
            return MockOutcome.Success;
        }

        var trimmed = simulateOutcome.Trim();
        if (string.Equals(trimmed, "Success", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Succeeded", StringComparison.OrdinalIgnoreCase))
        {
            return MockOutcome.Success;
        }

        if (string.Equals(trimmed, "Failure", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Failed", StringComparison.OrdinalIgnoreCase))
        {
            return MockOutcome.Failed;
        }

        if (string.Equals(trimmed, "Cancelled", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(trimmed, "Canceled", StringComparison.OrdinalIgnoreCase))
        {
            return MockOutcome.Cancelled;
        }

        throw PaymentOperationException.Validation(
            "simulateOutcome",
            "SimulateOutcome must be 'Success', 'Failure', or 'Cancelled'.",
            "invalid_simulate_outcome");
    }

    private void EnsureProviderEnabled(string provider)
    {
        if (string.Equals(provider, "Mock", StringComparison.Ordinal))
        {
            if (!_options.EnableMockProvider || (hostEnvironment?.IsProduction() == true && !_options.AllowMockInProduction))
            {
                throw new PaymentOperationException(
                    400,
                    "mock_provider_disabled",
                    "Payment provider disabled.",
                    "Mock payment provider is disabled in this environment.");
            }

            return;
        }

        if (string.Equals(provider, "Razorpay", StringComparison.Ordinal))
        {
            if (!_options.EnableRazorpay)
            {
                throw new PaymentOperationException(
                    400,
                    "razorpay_provider_disabled",
                    "Payment provider disabled.",
                    "Razorpay payment provider is not enabled.");
            }

            if (!RazorpayOptions.TryValidate(_razorpayOptions, razorpayEnabled: true, out var rzpError))
            {
                throw new PaymentOperationException(
                    400,
                    "razorpay_invalid_configuration",
                    "Razorpay configuration is invalid.",
                    rzpError);
            }
        }
    }

    private IPaymentGateway ResolveGateway(string provider)
    {
        var gateway = paymentGateways.FirstOrDefault(g =>
            string.Equals(g.ProviderName, provider, StringComparison.OrdinalIgnoreCase));

        if (gateway is null)
        {
            throw new PaymentOperationException(
                400,
                "provider_unavailable",
                "Payment provider unavailable.",
                $"Payment gateway for provider '{provider}' is not registered.");
        }

        return gateway;
    }

    private PaymentOrderResponseDto ToOrderResponseDto(PaymentTransaction tx)
        => new(
            PaymentTransactionId: tx.PaymentTransactionId,
            BillId: tx.BillId,
            Provider: tx.Provider,
            Status: tx.Status,
            GatewayOrderId: tx.GatewayOrderId ?? string.Empty,
            ReservedAmount: tx.ReservedAmount,
            AmountMinorUnits: tx.AmountMinorUnits,
            Currency: tx.Currency,
            ExpiresAtUtc: tx.ExpiresAtUtc,
            RazorpayKeyId: string.Equals(tx.Provider, RazorpayPaymentGateway.Provider, StringComparison.Ordinal)
                ? _razorpayOptions.KeyId.Trim()
                : null);

    private static PaymentResultDto ToResultDto(PaymentTransaction tx)
        => new(
            PaymentTransactionId: tx.PaymentTransactionId,
            BillId: tx.BillId,
            Provider: tx.Provider,
            PaymentMethod: tx.PaymentMethod,
            Amount: tx.Amount,
            Currency: tx.Currency,
            Status: tx.Status,
            GatewayOrderId: tx.GatewayOrderId,
            GatewayPaymentId: tx.GatewayPaymentId,
            ReceiptNumber: tx.ReceiptNumber,
            FailureCode: tx.FailureCode,
            FailureReason: tx.FailureReason,
            CreatedAtUtc: tx.CreatedAtUtc,
            VerifiedAtUtc: tx.VerifiedAtUtc,
            CompletedAtUtc: tx.CompletedAtUtc);

    private static bool IsUniqueConstraintViolation(DbUpdateException ex, out string? constraintName)
    {
        if (ex.InnerException is PostgresException pgEx && pgEx.SqlState == PostgresErrorCodes.UniqueViolation)
        {
            constraintName = pgEx.ConstraintName;
            return true;
        }

        constraintName = null;
        return false;
    }

    private static PaymentOperationException MapUniqueConstraintToException(string? constraintName, Exception inner)
    {
        return constraintName switch
        {
            "UQ_PaymentTransactions_SucceededBill" => new PaymentOperationException(
                409,
                "bill_already_paid",
                "Payment conflict.",
                "A succeeded payment has already been applied to this bill.",
                innerException: inner),
            "UQ_PaymentTransactions_ActiveOrder" => new PaymentOperationException(
                409,
                "active_checkout_exists",
                "Payment conflict.",
                "An active payment order already exists for this bill.",
                innerException: inner),
            "UQ_PaymentTransactions_IdempotencyKey" => new PaymentOperationException(
                409,
                "idempotency_key_conflict",
                "Payment conflict.",
                "A payment transaction with this idempotency key already exists for this bill.",
                innerException: inner),
            _ => new PaymentOperationException(
                409,
                "payment_conflict",
                "Payment conflict.",
                "A concurrent payment state conflict occurred. Retry with updated bill state.",
                innerException: inner)
        };
    }

    private static string SanitizeFailureReason(string? message, string fallback)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return fallback;
        }

        var trimmed = message.Trim();
        return trimmed.Length <= 500 ? trimmed : trimmed[..500];
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
