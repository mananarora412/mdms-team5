using MDMS.Application.DTOs;
using MDMS.Application.Events;

namespace MDMS.Application.Interfaces;

/// <summary>
/// Common transactional ingestion boundary for simulator and command-acquired meter readings (M05 — Manan).
/// </summary>
public interface IMeterReadingIngestor
{
    Task<ReadingIngestionResult> IngestAsync(IngestReadingCommand command, CancellationToken cancellationToken = default);
}

/// <summary>
/// Executes a single bounded, fair simulation cycle over active meters (M05 — Manan).
/// </summary>
public interface IReadingSimulatorService
{
    Task<SimulatorCycleResult> RunCycleAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Injectable randomness abstraction for deterministic simulator testing (M05).
/// </summary>
public interface ISimulatorRandomSource
{
    double NextDouble();
}

/// <summary>
/// Pure tariff calculation engine supporting official Slab and Fixed modes (M06 — Manan).
/// </summary>
public interface ITariffCalculator
{
    TariffCalculationResult Calculate(decimal units, TariffConfigSnapshot config);
}

/// <summary>
/// Monthly and manual meter-level billing orchestration and overdue processing (M06 — Manan).
/// </summary>
public interface IBillingService
{
    Task<GenerateBillsResponse> GenerateMonthlyBillsAsync(
        GenerateBillsRequest request,
        int? actorUserId,
        CancellationToken cancellationToken = default);

    Task<int> ProcessOverdueBillsAsync(CancellationToken cancellationToken = default);
}

public sealed record GatewayOrderResult(
    bool Succeeded,
    string? GatewayOrderId,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    bool IsAmbiguous = false);

public sealed record GatewayVerificationResult(
    bool Succeeded,
    bool IsSignatureValid,
    bool IsCaptured,
    string? GatewayPaymentId,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    string? GatewayOrderId = null,
    long? VerifiedAmountMinorUnits = null,
    string? VerifiedCurrency = null,
    string? GatewayStatus = null,
    string? PaymentMethod = null,
    bool IsTransientFailure = false);

/// <summary>
/// Provider abstraction implemented by MockPaymentGateway and RazorpayPaymentGateway (M07 — Manan).
/// </summary>
public interface IPaymentGateway
{
    string ProviderName { get; }

    Task<GatewayOrderResult> CreateOrderAsync(
        int billId,
        long amountMinorUnits,
        string currency,
        string idempotencyKey,
        CancellationToken cancellationToken = default);

    Task<GatewayVerificationResult> VerifyPaymentAsync(
        string gatewayOrderId,
        string gatewayPaymentId,
        string? signature,
        long expectedAmountMinorUnits,
        string expectedCurrency,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Backend payment lifecycle, concurrency reservation, verification, and webhook reconciliation (M07 — Manan).
/// </summary>
public interface IPaymentService
{
    Task<PaymentOrderResponseDto> CreateOrderAsync(
        int billId,
        int actorUserId,
        CreatePaymentOrderRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentResultDto> ExecuteMockAsync(
        int billId,
        int actorUserId,
        ExecuteMockPaymentRequest request,
        CancellationToken cancellationToken = default);

    Task<PaymentResultDto> VerifyRazorpayAsync(
        int actorUserId,
        VerifyRazorpayPaymentRequest request,
        CancellationToken cancellationToken = default);

    Task HandleRazorpayWebhookAsync(
        string rawBody,
        string signatureHeader,
        CancellationToken cancellationToken = default);
}

public sealed record PaymentReconciliationResult(
    int ScannedCount,
    int SettledCount,
    int CapturedUnappliedCount,
    int ExpiredCount,
    int FailedCount,
    int StillPendingCount,
    int ErrorCount);

/// <summary>
/// Bounded, webhook-independent payment reconciliation for pending, ambiguous, and expired orders (M07.3 — Manan).
/// </summary>
public interface IPaymentReconciliationService
{
    Task<PaymentReconciliationResult> ReconcilePendingPaymentsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Scoped query service for payment transaction history and receipt metadata (S02 — Sai Varsha).
/// </summary>
public interface IPaymentReadService
{
    Task<ScopedReadResult<PagedResult<PaymentTransactionDto>>> GetPagedAsync(
        PaymentPagedQuery query,
        CancellationToken cancellationToken = default);

    Task<MutationResult<PaymentReceiptMetadataDto>> GetReceiptMetadataAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default);

    Task<MutationResult<PaymentReceiptDocumentDto>> GetReceiptDocumentAsync(
        long paymentTransactionId,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Publishes persisted meter commands to RabbitMQ after database commit (M03/M04 — Manan).
/// </summary>
public interface IBulkCommandPublisher
{
    Task<bool> PublishAsync(MeterCommandMessage message, CancellationToken cancellationToken = default);
}

public enum CommandProcessingStatus
{
    Succeeded = 0,
    RetryableFailure = 1,
    TerminalFailure = 2
}

public sealed record CommandProcessingOutcome(
    CommandProcessingStatus Status,
    string? Reason = null)
{
    public static CommandProcessingOutcome Succeeded() => new(CommandProcessingStatus.Succeeded);

    public static CommandProcessingOutcome Retryable(string reason) => new(CommandProcessingStatus.RetryableFailure, reason);

    public static CommandProcessingOutcome Terminal(string reason) => new(CommandProcessingStatus.TerminalFailure, reason);
}

/// <summary>
/// Scoped handler invoked by the Worker RabbitMQ consumer for each validated MeterCommandMessage (implemented in M04).
/// </summary>
public interface IMeterCommandMessageHandler
{
    Task<CommandProcessingOutcome> HandleAsync(MeterCommandMessage message, CancellationToken cancellationToken = default);
}

/// <summary>
/// API-facing bulk meter command submission and scoped history/status query service (M04 — Manan).
/// </summary>
public interface IMeterCommandService
{
    Task<MutationResult<BulkCommandSubmissionResponse>> SubmitBulkAsync(
        SubmitBulkCommandRequest request,
        CancellationToken cancellationToken = default);

    Task<ScopedReadResult<PagedResult<BulkCommandRequestDto>>> GetPagedRequestsAsync(
        BulkCommandPagedQuery query,
        CancellationToken cancellationToken = default);

    Task<ScopedReadResult<BulkCommandSummaryDto>> GetRequestSummaryAsync(
        long requestId,
        CancellationToken cancellationToken = default);

    Task<ScopedReadResult<PagedResult<MeterCommandDto>>> GetPagedCommandsAsync(
        long requestId,
        MeterCommandPagedQuery query,
        CancellationToken cancellationToken = default);
}

public sealed record PingSimulationResult(
    bool Reachable,
    int LatencyMs,
    bool IsTransientFailure,
    string? FailureReason = null);

/// <summary>
/// Deterministic, testable Ping Meter simulator used by Worker command processing (M04 — Manan).
/// </summary>
public interface IMeterPingSimulator
{
    Task<PingSimulationResult> PingAsync(
        int meterId,
        string meterNumber,
        string meterStatus,
        int attemptNumber,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Durable PostgreSQL-backed recovery for unpublished, stale queued, and stale processing meter commands (M04 — Manan).
/// </summary>
public interface ICommandRecoveryService
{
    Task<int> RecoverPendingAndStaleCommandsAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Evaluates the 4 automated alert rules against committed readings and inactivity windows (A01 — Aroma).
/// </summary>
public interface IAlertEvaluator
{
    Task<int> EvaluateBatchAsync(ReadingEvaluationBatch batch, CancellationToken cancellationToken = default);

    Task<int> EvaluateInactiveMetersAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Dispatches preference-aware InApp, Email, and SMS notifications with bounded retries (S01 — Sai Varsha).
/// </summary>
public interface INotificationDispatcher
{
    Task DispatchEventAsync(
        string eventId,
        string eventType,
        string payloadJson,
        Guid correlationId,
        CancellationToken cancellationToken = default);

    Task<int> RetryPendingDeliveriesAsync(CancellationToken cancellationToken = default);
}

public static class SmsErrorCodes
{
    public const string InvalidPhoneNumber = "invalid_phone_number";
    public const string EmptyMessage = "empty_message";
    public const string MessageTooLong = "message_too_long";
    public const string ProviderNotConfigured = "provider_not_configured";
    public const string UnsupportedProvider = "unsupported_provider";
    public const string ProviderRejected = "provider_rejected";
    public const string TransientFailure = "transient_failure";
}

public sealed record SmsSendResult(
    bool Accepted,
    bool IsSimulated,
    string? ProviderMessageId = null,
    string? ErrorCode = null,
    string? ErrorMessage = null,
    bool IsRetryable = false)
{
    public static SmsSendResult ProviderAccepted(string providerMessageId) =>
        new(
            Accepted: true,
            IsSimulated: false,
            ProviderMessageId: providerMessageId);

    public static SmsSendResult Simulated(string providerMessageId) =>
        new(
            Accepted: true,
            IsSimulated: true,
            ProviderMessageId: providerMessageId);

    public static SmsSendResult Failed(
        string errorCode,
        string errorMessage,
        bool isRetryable = false) =>
        new(
            Accepted: false,
            IsSimulated: false,
            ProviderMessageId: null,
            ErrorCode: errorCode,
            ErrorMessage: errorMessage,
            IsRetryable: isRetryable);
}

/// <summary>
/// Provider-independent SMS transport interface (M08 — Manan).
/// </summary>
public interface ISmsSender
{
    Task<SmsSendResult> SendAsync(
        string phoneNumber,
        string message,
        string? templateId = null,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Generic templated email delivery abstraction for automated notifications (S01 — Sai Varsha).
/// </summary>
public interface INotificationEmailSender
{
    Task<EmailSendResult> SendNotificationEmailAsync(
        string recipientEmail,
        string recipientName,
        string subject,
        string htmlBody,
        string plainTextBody,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Persists durable BusinessEvents within the caller's DbContext transaction (M02/M06/M07/A01).
/// </summary>
public interface IBusinessEventPublisher
{
    void Stage<TPayload>(BusinessEventEnvelope<TPayload> envelope);
}

/// <summary>
/// Claims and dispatches pending BusinessEvents with bounded retries (Worker / S01).
/// </summary>
public interface IBusinessEventProcessor
{
    Task<int> ProcessPendingAsync(int batchSize, CancellationToken cancellationToken = default);
}

/// <summary>
/// Scans unpaid Pending bills approaching their business-timezone DueDate and stages
/// deduplicated BillDueSoon business events (S01 — Sai Varsha).
/// </summary>
public interface IDueReminderScanner
{
    Task<int> ScanAndStageDueSoonRemindersAsync(CancellationToken cancellationToken = default);
}

/// <summary>
/// Scoped query service for persisted per-channel notification delivery outcomes (S01 — Sai Varsha).
/// </summary>
public interface INotificationDeliveryReadService
{
    Task<ScopedReadResult<PagedResult<NotificationDeliveryDto>>> GetPagedAsync(
        NotificationDeliveryPagedQuery query,
        CancellationToken cancellationToken = default);
}

/// <summary>
/// Executes retention dry-runs and bounded cleanup while preserving billing/financial records (A02 — Aroma).
/// </summary>
public interface IRetentionService
{
    Task<RetentionRunResultDto> RunAsync(
        bool dryRun,
        int? actorUserId,
        CancellationToken cancellationToken = default);
}

public sealed class RetentionExecutionInProgressException : InvalidOperationException
{
    public RetentionExecutionInProgressException()
        : base("A retention run is already in progress. Try again after it finishes.") { }
}

/// <summary>
/// Publishes best-effort SignalR invalidations via Worker-to-API bridge or in-process hub (M09 — Manan).
/// </summary>
public interface IRealtimeNotifier
{
    Task PublishInvalidationAsync(RealtimeInvalidationEvent invalidation, CancellationToken cancellationToken = default);
}

/// <summary>
/// Evaluates configurable database-backed role permissions underneath immutable role/zone/owner boundaries (M10.2).
/// </summary>
public interface IRolePermissionEvaluator
{
    Task<bool> IsGrantedAsync(string roleName, string permissionKey, CancellationToken cancellationToken = default);

    Task EnsureGrantedAsync(CurrentUserContext user, string permissionKey, CancellationToken cancellationToken = default);

    Task<IReadOnlyDictionary<string, bool>> GetEffectivePermissionsAsync(string roleName, CancellationToken cancellationToken = default);
}

/// <summary>
/// Enterprise-only role-permissions matrix read and atomic update service (M10.2).
/// </summary>
public interface IRolePermissionManagementService
{
    Task<RolePermissionMatrixDto> GetMatrixAsync(CancellationToken cancellationToken = default);

    Task<MutationResult<RolePermissionMatrixDto>> UpdateMatrixAsync(
        UpdateRolePermissionsRequest request,
        CancellationToken cancellationToken = default);
}
