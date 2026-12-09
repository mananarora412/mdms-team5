using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Razorpay Test Mode payment gateway implemented over Razorpay REST API v1 (M07.2 — Manan).
/// Strictly enforces Test Mode Key IDs (rzp_test_*) and never executes live-mode transactions.
/// </summary>
public sealed class RazorpayPaymentGateway(
    HttpClient httpClient,
    IOptions<PaymentOptions> paymentOptions,
    IOptions<RazorpayOptions> razorpayOptions,
    ILogger<RazorpayPaymentGateway> logger) : IPaymentGateway
{
    public const string Provider = "Razorpay";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly PaymentOptions _paymentOptions = paymentOptions.Value;
    private readonly RazorpayOptions _razorpayOptions = razorpayOptions.Value;

    public string ProviderName => Provider;

    public async Task<GatewayOrderResult> CreateOrderAsync(
        int billId,
        long amountMinorUnits,
        string currency,
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateTestModeConfiguration(out var configCode, out var configError))
        {
            return new GatewayOrderResult(false, null, configCode, configError, IsAmbiguous: false);
        }

        if (amountMinorUnits <= 0 || string.IsNullOrWhiteSpace(currency))
        {
            return new GatewayOrderResult(false, null, "invalid_order_parameters", "Order amount and currency must be valid.", IsAmbiguous: false);
        }

        var payload = new
        {
            amount = amountMinorUnits,
            currency = currency.Trim().ToUpperInvariant(),
            receipt = BuildReceiptReference(billId, idempotencyKey),
            payment_capture = 1,
            notes = new Dictionary<string, string>
            {
                ["billId"] = billId.ToString(),
                ["idempotencyKey"] = idempotencyKey
            }
        };

        using var request = CreateAuthorizedRequest(HttpMethod.Post, "orders");
        request.Content = new StringContent(JsonSerializer.Serialize(payload, JsonOptions), Encoding.UTF8, "application/json");

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var isTransient = (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout;
                var errorDesc = TryExtractRazorpayError(body) ?? $"Razorpay order creation returned HTTP {(int)response.StatusCode}.";
                logger.LogWarning(
                    "Razorpay CreateOrder failed for Bill {BillId} with HTTP {StatusCode} (Transient: {IsTransient}).",
                    billId,
                    (int)response.StatusCode,
                    isTransient);

                return new GatewayOrderResult(
                    Succeeded: false,
                    GatewayOrderId: null,
                    ErrorCode: isTransient ? "gateway_upstream_error" : "gateway_order_rejected",
                    ErrorMessage: errorDesc,
                    IsAmbiguous: isTransient);
            }

            var order = JsonSerializer.Deserialize<RazorpayOrderResponse>(body, JsonOptions);
            if (order is null || string.IsNullOrWhiteSpace(order.Id))
            {
                return new GatewayOrderResult(
                    Succeeded: false,
                    GatewayOrderId: null,
                    ErrorCode: "gateway_invalid_response",
                    ErrorMessage: "Razorpay returned an empty order identifier.",
                    IsAmbiguous: true);
            }

            return new GatewayOrderResult(Succeeded: true, GatewayOrderId: order.Id.Trim());
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Razorpay CreateOrder timed out for Bill {BillId}.", billId);
            return new GatewayOrderResult(
                Succeeded: false,
                GatewayOrderId: null,
                ErrorCode: "gateway_timeout",
                ErrorMessage: "Timed out waiting for Razorpay order creation.",
                IsAmbiguous: true);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Razorpay CreateOrder network failure for Bill {BillId}.", billId);
            return new GatewayOrderResult(
                Succeeded: false,
                GatewayOrderId: null,
                ErrorCode: "gateway_unreachable",
                ErrorMessage: "Unable to reach Razorpay API.",
                IsAmbiguous: true);
        }
    }

    public async Task<GatewayVerificationResult> VerifyPaymentAsync(
        string gatewayOrderId,
        string gatewayPaymentId,
        string? signature,
        long expectedAmountMinorUnits,
        string expectedCurrency,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateTestModeConfiguration(out var configCode, out var configError))
        {
            return new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: false,
                IsCaptured: false,
                GatewayPaymentId: null,
                ErrorCode: configCode,
                ErrorMessage: configError);
        }

        if (string.IsNullOrWhiteSpace(gatewayOrderId) ||
            string.IsNullOrWhiteSpace(gatewayPaymentId) ||
            string.IsNullOrWhiteSpace(signature))
        {
            return new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: false,
                IsCaptured: false,
                GatewayPaymentId: null,
                ErrorCode: "invalid_verification_payload",
                ErrorMessage: "Razorpay order ID, payment ID, and signature are required.");
        }

        var trimmedOrderId = gatewayOrderId.Trim();
        var trimmedPaymentId = gatewayPaymentId.Trim();
        var trimmedSignature = signature.Trim();

        if (!VerifyCheckoutSignature(trimmedOrderId, trimmedPaymentId, trimmedSignature, _razorpayOptions.KeySecret))
        {
            return new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: false,
                IsCaptured: false,
                GatewayPaymentId: trimmedPaymentId,
                ErrorCode: "invalid_razorpay_signature",
                ErrorMessage: "Razorpay payment signature verification failed.");
        }

        using var request = CreateAuthorizedRequest(HttpMethod.Get, $"payments/{Uri.EscapeDataString(trimmedPaymentId)}");

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var isTransient = (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout;
                var errorDesc = TryExtractRazorpayError(body) ?? $"Razorpay payment lookup returned HTTP {(int)response.StatusCode}.";
                logger.LogWarning(
                    "Razorpay payment lookup for {PaymentId} failed with HTTP {StatusCode} (Transient: {IsTransient}).",
                    trimmedPaymentId,
                    (int)response.StatusCode,
                    isTransient);

                return new GatewayVerificationResult(
                    Succeeded: false,
                    IsSignatureValid: true,
                    IsCaptured: false,
                    GatewayPaymentId: trimmedPaymentId,
                    ErrorCode: isTransient ? "razorpay_verification_unavailable" : "razorpay_payment_lookup_failed",
                    ErrorMessage: errorDesc,
                    GatewayOrderId: trimmedOrderId,
                    IsTransientFailure: isTransient);
            }

            var payment = JsonSerializer.Deserialize<RazorpayPaymentResponse>(body, JsonOptions);
            if (payment is null || string.IsNullOrWhiteSpace(payment.Id))
            {
                return new GatewayVerificationResult(
                    Succeeded: false,
                    IsSignatureValid: true,
                    IsCaptured: false,
                    GatewayPaymentId: trimmedPaymentId,
                    ErrorCode: "razorpay_invalid_response",
                    ErrorMessage: "Razorpay returned an invalid payment payload.",
                    GatewayOrderId: trimmedOrderId,
                    IsTransientFailure: true);
            }

            var normalizedExpectedCurrency = expectedCurrency.Trim().ToUpperInvariant();
            var normalizedActualCurrency = (payment.Currency ?? string.Empty).Trim().ToUpperInvariant();

            if (!string.Equals(payment.Id, trimmedPaymentId, StringComparison.Ordinal) ||
                !string.Equals(payment.OrderId, trimmedOrderId, StringComparison.Ordinal) ||
                payment.Amount != expectedAmountMinorUnits ||
                !string.Equals(normalizedActualCurrency, normalizedExpectedCurrency, StringComparison.Ordinal))
            {
                return new GatewayVerificationResult(
                    Succeeded: false,
                    IsSignatureValid: true,
                    IsCaptured: false,
                    GatewayPaymentId: payment.Id,
                    ErrorCode: "razorpay_payment_mismatch",
                    ErrorMessage: "Razorpay payment details do not match the reserved order, amount, or currency.",
                    GatewayOrderId: payment.OrderId,
                    VerifiedAmountMinorUnits: payment.Amount,
                    VerifiedCurrency: normalizedActualCurrency,
                    GatewayStatus: payment.Status,
                    PaymentMethod: MapRazorpayMethod(payment.Method));
            }

            var isCaptured = string.Equals(payment.Status, "captured", StringComparison.OrdinalIgnoreCase) && payment.Captured;
            var normalizedMethod = MapRazorpayMethod(payment.Method);

            if (isCaptured)
            {
                return new GatewayVerificationResult(
                    Succeeded: true,
                    IsSignatureValid: true,
                    IsCaptured: true,
                    GatewayPaymentId: payment.Id,
                    GatewayOrderId: payment.OrderId,
                    VerifiedAmountMinorUnits: payment.Amount,
                    VerifiedCurrency: normalizedActualCurrency,
                    GatewayStatus: "captured",
                    PaymentMethod: normalizedMethod);
            }

            var isPendingCapture = string.Equals(payment.Status, "authorized", StringComparison.OrdinalIgnoreCase)
                || string.Equals(payment.Status, "created", StringComparison.OrdinalIgnoreCase);

            return new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: true,
                IsCaptured: false,
                GatewayPaymentId: payment.Id,
                ErrorCode: isPendingCapture
                    ? "payment_pending_capture"
                    : (payment.ErrorCode ?? "razorpay_payment_failed"),
                ErrorMessage: isPendingCapture
                    ? "Payment is authorized at Razorpay and awaiting capture."
                    : (payment.ErrorDescription ?? "Razorpay payment did not succeed."),
                GatewayOrderId: payment.OrderId,
                VerifiedAmountMinorUnits: payment.Amount,
                VerifiedCurrency: normalizedActualCurrency,
                GatewayStatus: payment.Status,
                PaymentMethod: normalizedMethod);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Razorpay payment lookup timed out for {PaymentId}.", trimmedPaymentId);
            return new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: true,
                IsCaptured: false,
                GatewayPaymentId: trimmedPaymentId,
                ErrorCode: "razorpay_verification_timeout",
                ErrorMessage: "Timed out verifying payment status with Razorpay.",
                GatewayOrderId: trimmedOrderId,
                IsTransientFailure: true);
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Razorpay payment lookup network error for {PaymentId}.", trimmedPaymentId);
            return new GatewayVerificationResult(
                Succeeded: false,
                IsSignatureValid: true,
                IsCaptured: false,
                GatewayPaymentId: trimmedPaymentId,
                ErrorCode: "razorpay_verification_unreachable",
                ErrorMessage: "Unable to reach Razorpay API to verify payment status.",
                GatewayOrderId: trimmedOrderId,
                IsTransientFailure: true);
        }
    }

    /// <summary>
    /// Retrieves payments associated with a Razorpay order for M07.3 reconciliation.
    /// </summary>
    public async Task<IReadOnlyList<RazorpayOrderPaymentItem>> FetchOrderPaymentsAsync(
        string gatewayOrderId,
        CancellationToken cancellationToken = default)
    {
        var result = await FetchOrderPaymentsWithStatusAsync(gatewayOrderId, cancellationToken);
        return result.Items;
    }

    public async Task<RazorpayOrderPaymentsResult> FetchOrderPaymentsWithStatusAsync(
        string gatewayOrderId,
        CancellationToken cancellationToken = default)
    {
        if (!TryValidateTestModeConfiguration(out var configCode, out var configError))
        {
            return new RazorpayOrderPaymentsResult(false, [], IsTransientFailure: false, configCode, configError);
        }

        if (string.IsNullOrWhiteSpace(gatewayOrderId))
        {
            return new RazorpayOrderPaymentsResult(false, [], IsTransientFailure: false, "invalid_order_id", "GatewayOrderId is required.");
        }

        var trimmedOrderId = gatewayOrderId.Trim();
        using var request = CreateAuthorizedRequest(
            HttpMethod.Get,
            $"orders/{Uri.EscapeDataString(trimmedOrderId)}/payments");

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                var isTransient = (int)response.StatusCode >= 500 || response.StatusCode == HttpStatusCode.RequestTimeout;
                var errorDesc = TryExtractRazorpayError(body) ?? $"Razorpay order payments lookup returned HTTP {(int)response.StatusCode}.";
                logger.LogWarning(
                    "Razorpay order payments lookup for {OrderId} failed with HTTP {StatusCode} (Transient: {IsTransient}).",
                    trimmedOrderId,
                    (int)response.StatusCode,
                    isTransient);

                return new RazorpayOrderPaymentsResult(
                    Succeeded: false,
                    Items: [],
                    IsTransientFailure: isTransient,
                    ErrorCode: isTransient ? "razorpay_lookup_unavailable" : "razorpay_lookup_rejected",
                    ErrorMessage: errorDesc);
            }

            var collection = JsonSerializer.Deserialize<RazorpayOrderPaymentsCollection>(body, JsonOptions);
            return new RazorpayOrderPaymentsResult(
                Succeeded: true,
                Items: collection?.Items ?? [],
                IsTransientFailure: false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            logger.LogWarning("Razorpay order payments lookup timed out for {OrderId}.", trimmedOrderId);
            return new RazorpayOrderPaymentsResult(
                Succeeded: false,
                Items: [],
                IsTransientFailure: true,
                ErrorCode: "razorpay_lookup_timeout",
                ErrorMessage: "Timed out querying Razorpay order payments.");
        }
        catch (HttpRequestException ex)
        {
            logger.LogWarning(ex, "Razorpay order payments lookup network error for {OrderId}.", trimmedOrderId);
            return new RazorpayOrderPaymentsResult(
                Succeeded: false,
                Items: [],
                IsTransientFailure: true,
                ErrorCode: "razorpay_lookup_unreachable",
                ErrorMessage: "Unable to reach Razorpay API for order payments.");
        }
    }

    public static bool VerifyCheckoutSignature(
        string orderId,
        string paymentId,
        string signatureHex,
        string keySecret)
    {
        if (string.IsNullOrWhiteSpace(orderId) ||
            string.IsNullOrWhiteSpace(paymentId) ||
            string.IsNullOrWhiteSpace(signatureHex) ||
            string.IsNullOrWhiteSpace(keySecret))
        {
            return false;
        }

        var payload = $"{orderId}|{paymentId}";
        var keyBytes = Encoding.UTF8.GetBytes(keySecret);
        var payloadBytes = Encoding.UTF8.GetBytes(payload);
        var expectedHash = HMACSHA256.HashData(keyBytes, payloadBytes);
        var expectedHexBytes = Encoding.ASCII.GetBytes(Convert.ToHexString(expectedHash).ToLowerInvariant());
        var actualHexBytes = Encoding.ASCII.GetBytes(signatureHex.Trim().ToLowerInvariant());

        return expectedHexBytes.Length == actualHexBytes.Length
            && CryptographicOperations.FixedTimeEquals(expectedHexBytes, actualHexBytes);
    }

    private bool TryValidateTestModeConfiguration(out string errorCode, out string errorMessage)
    {
        if (!_paymentOptions.EnableRazorpay)
        {
            errorCode = "razorpay_provider_disabled";
            errorMessage = "Razorpay payment provider is not enabled.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(_razorpayOptions.KeyId) || string.IsNullOrWhiteSpace(_razorpayOptions.KeySecret))
        {
            errorCode = "razorpay_credentials_missing";
            errorMessage = "Razorpay Test Mode credentials are not configured.";
            return false;
        }

        if (!_razorpayOptions.KeyId.Trim().StartsWith("rzp_test_", StringComparison.Ordinal))
        {
            errorCode = "razorpay_live_mode_prohibited";
            errorMessage = "Only Razorpay Test Mode keys (rzp_test_*) are permitted.";
            return false;
        }

        errorCode = string.Empty;
        errorMessage = string.Empty;
        return true;
    }

    private HttpRequestMessage CreateAuthorizedRequest(HttpMethod method, string relativePath)
    {
        var baseUri = new Uri(_razorpayOptions.BaseUrl.EndsWith('/') ? _razorpayOptions.BaseUrl : _razorpayOptions.BaseUrl + "/");
        var requestUri = new Uri(baseUri, relativePath);
        var request = new HttpRequestMessage(method, requestUri);
        var credentials = Convert.ToBase64String(Encoding.ASCII.GetBytes($"{_razorpayOptions.KeyId.Trim()}:{_razorpayOptions.KeySecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);
        return request;
    }

    private static string BuildReceiptReference(int billId, string idempotencyKey)
    {
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)))[..12].ToLowerInvariant();
        var receipt = $"mdms-b{billId}-{hash}";
        return receipt.Length <= 40 ? receipt : receipt[..40];
    }

    private static string? MapRazorpayMethod(string? razorpayMethod)
    {
        if (string.IsNullOrWhiteSpace(razorpayMethod))
        {
            return null;
        }

        return razorpayMethod.Trim().ToLowerInvariant() switch
        {
            "upi" => "UPI",
            "card" => "Card",
            "netbanking" => "NetBanking",
            _ => razorpayMethod.Trim()
        };
    }

    private static string? TryExtractRazorpayError(string body)
    {
        if (string.IsNullOrWhiteSpace(body))
        {
            return null;
        }

        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("error", out var errorObj) &&
                errorObj.TryGetProperty("description", out var desc) &&
                desc.ValueKind == JsonValueKind.String)
            {
                return desc.GetString();
            }
        }
        catch (JsonException)
        {
        }

        return null;
    }

    private sealed class RazorpayOrderResponse
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }
    }

    private sealed class RazorpayPaymentResponse
    {
        [JsonPropertyName("id")]
        public string? Id { get; set; }

        [JsonPropertyName("order_id")]
        public string? OrderId { get; set; }

        [JsonPropertyName("amount")]
        public long Amount { get; set; }

        [JsonPropertyName("currency")]
        public string? Currency { get; set; }

        [JsonPropertyName("status")]
        public string? Status { get; set; }

        [JsonPropertyName("captured")]
        public bool Captured { get; set; }

        [JsonPropertyName("method")]
        public string? Method { get; set; }

        [JsonPropertyName("error_code")]
        public string? ErrorCode { get; set; }

        [JsonPropertyName("error_description")]
        public string? ErrorDescription { get; set; }
    }

    private sealed class RazorpayOrderPaymentsCollection
    {
        [JsonPropertyName("items")]
        public List<RazorpayOrderPaymentItem> Items { get; set; } = [];
    }

    public sealed record RazorpayOrderPaymentsResult(
        bool Succeeded,
        IReadOnlyList<RazorpayOrderPaymentItem> Items,
        bool IsTransientFailure,
        string? ErrorCode = null,
        string? ErrorMessage = null);

    public sealed record RazorpayOrderPaymentItem(
        [property: JsonPropertyName("id")] string? Id,
        [property: JsonPropertyName("order_id")] string? OrderId,
        [property: JsonPropertyName("amount")] long Amount,
        [property: JsonPropertyName("currency")] string? Currency,
        [property: JsonPropertyName("status")] string? Status,
        [property: JsonPropertyName("captured")] bool Captured,
        [property: JsonPropertyName("method")] string? Method,
        [property: JsonPropertyName("error_code")] string? ErrorCode = null,
        [property: JsonPropertyName("error_description")] string? ErrorDescription = null);
}
