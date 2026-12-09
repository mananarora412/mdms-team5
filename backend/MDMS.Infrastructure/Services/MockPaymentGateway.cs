using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Internal mock payment gateway for local development and deterministic testing (M07.1 — Manan).
/// Never generates Razorpay-formatted identifiers or signatures.
/// </summary>
public sealed class MockPaymentGateway(
    IOptions<PaymentOptions> paymentOptions,
    IHostEnvironment? hostEnvironment = null) : IPaymentGateway
{
    public const string Provider = "Mock";
    private readonly PaymentOptions _options = paymentOptions.Value;

    public string ProviderName => Provider;

    public Task<GatewayOrderResult> CreateOrderAsync(
        int billId,
        long amountMinorUnits,
        string currency,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled())
        {
            return Task.FromResult(new GatewayOrderResult(
                Succeeded: false,
                GatewayOrderId: null,
                ErrorCode: "mock_provider_disabled",
                ErrorMessage: "Mock payment provider is disabled in this environment."));
        }

        if (amountMinorUnits <= 0 || string.IsNullOrWhiteSpace(currency))
        {
            return Task.FromResult(new GatewayOrderResult(
                Succeeded: false,
                GatewayOrderId: null,
                ErrorCode: "invalid_order_parameters",
                ErrorMessage: "Order amount and currency must be valid."));
        }

        var orderId = $"MOCK-ORD-{billId}-{Guid.NewGuid():N}"[..Math.Min(48, $"MOCK-ORD-{billId}-{Guid.NewGuid():N}".Length)];
        return Task.FromResult(new GatewayOrderResult(
            Succeeded: true,
            GatewayOrderId: orderId));
    }

    public Task<GatewayVerificationResult> VerifyPaymentAsync(
        string gatewayOrderId,
        string gatewayPaymentId,
        string? signature,
        long expectedAmountMinorUnits,
        string expectedCurrency,
        CancellationToken cancellationToken = default)
    {
        if (!IsEnabled())
        {
            return Task.FromResult(new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: false,
                IsCaptured: false,
                GatewayPaymentId: null,
                ErrorCode: "mock_provider_disabled",
                ErrorMessage: "Mock payment provider is disabled in this environment."));
        }

        if (string.IsNullOrWhiteSpace(gatewayOrderId) || !gatewayOrderId.StartsWith("MOCK-ORD-", StringComparison.Ordinal))
        {
            return Task.FromResult(new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: false,
                IsCaptured: false,
                GatewayPaymentId: null,
                ErrorCode: "invalid_mock_order_id",
                ErrorMessage: "Gateway order identifier is not a valid mock order."));
        }

        if (string.IsNullOrWhiteSpace(gatewayPaymentId) || !gatewayPaymentId.StartsWith("MOCK-PAY-", StringComparison.Ordinal))
        {
            return Task.FromResult(new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: false,
                IsCaptured: false,
                GatewayPaymentId: null,
                ErrorCode: "invalid_mock_payment_id",
                ErrorMessage: "Gateway payment identifier is not a valid mock payment."));
        }

        return Task.FromResult(new GatewayVerificationResult(
            Succeeded: true,
            IsSignatureValid: true,
            IsCaptured: true,
            GatewayPaymentId: gatewayPaymentId));
    }

    public static string GenerateMockPaymentId(long paymentTransactionId)
    {
        var token = Guid.NewGuid().ToString("N")[..12].ToUpperInvariant();
        return $"MOCK-PAY-{paymentTransactionId:D6}-{token}";
    }

    private bool IsEnabled()
        => _options.EnableMockProvider
            && (hostEnvironment?.IsProduction() != true || _options.AllowMockInProduction);
}
