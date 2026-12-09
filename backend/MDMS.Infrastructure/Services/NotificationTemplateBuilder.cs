using System.Globalization;
using System.Net;
using System.Text.Json;
using MDMS.Application.Configuration;
using MDMS.Application.Events;

namespace MDMS.Infrastructure.Services;

internal sealed record RenderedNotificationContent(
    string NotificationType,
    string RelatedEntityType,
    long? RelatedEntityId,
    string Title,
    string Message,
    string EmailSubject,
    string EmailHtmlBody,
    string EmailPlainTextBody,
    string SmsBody,
    string SmsTemplateId);

/// <summary>
/// Builds minimal, safe, HTML-encoded notification copy for in-app, email, and SMS channels
/// without exposing sensitive tokens, payment card fields, or internal stack traces.
/// </summary>
internal static class NotificationTemplateBuilder
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static bool TryBuild(
        string eventType,
        string payloadJson,
        string? recipientName,
        bool isZoneAdminAlertCopy,
        out RenderedNotificationContent content)
    {
        content = null!;
        var displayName = string.IsNullOrWhiteSpace(recipientName) ? "Customer" : recipientName.Trim();

        switch (eventType)
        {
            case "BillGenerated":
            {
                var payload = JsonSerializer.Deserialize<BillGeneratedPayload>(payloadJson, JsonOptions);
                if (payload is null) return false;
                var amountText = FormatAmount(payload.Currency, payload.TotalAmount);
                var periodText = payload.BillingMonth.ToString("MMM yyyy", CultureInfo.InvariantCulture);
                var dueText = payload.DueDate.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
                var title = $"Monthly bill generated ({periodText})";
                var msg = $"Your electricity bill for {periodText} ({amountText}) is ready. Due date: {dueText}.";
                content = BuildRendered(
                    "Billing",
                    "Bill",
                    payload.BillId,
                    title,
                    msg,
                    $"MDMS: Monthly Bill Ready ({periodText})",
                    displayName,
                    msg,
                    $"MDMS: Bill for {periodText} of {amountText} is generated. Due {dueText}.",
                    "MDMS_BILL_GENERATED");
                return true;
            }
            case "BillDueSoon":
            {
                var payload = JsonSerializer.Deserialize<BillDueSoonPayload>(payloadJson, JsonOptions);
                if (payload is null) return false;
                var amountText = FormatAmount(payload.Currency, payload.TotalAmount);
                var periodText = payload.BillingMonth.ToString("MMM yyyy", CultureInfo.InvariantCulture);
                var dueText = payload.DueDate.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);
                var title = $"Bill due reminder ({periodText})";
                var msg = $"Your electricity bill for {periodText} ({amountText}) is due on {dueText}.";
                content = BuildRendered(
                    "Billing",
                    "Bill",
                    payload.BillId,
                    title,
                    msg,
                    $"MDMS: Payment Due Soon ({dueText})",
                    displayName,
                    msg,
                    $"MDMS: Reminder - Bill for {periodText} ({amountText}) is due on {dueText}.",
                    "MDMS_BILL_DUE_SOON");
                return true;
            }
            case "BillOverdue":
            {
                var payload = JsonSerializer.Deserialize<BillOverduePayload>(payloadJson, JsonOptions);
                if (payload is null) return false;
                var totalText = FormatAmount(payload.Currency, payload.TotalAmount);
                var feeText = FormatAmount(payload.Currency, payload.LateFee);
                var periodText = payload.BillingMonth.ToString("MMM yyyy", CultureInfo.InvariantCulture);
                var title = $"Bill overdue ({periodText})";
                var msg = $"Your bill for {periodText} is overdue. Total payable including {feeText} late fee is {totalText}.";
                content = BuildRendered(
                    "Billing",
                    "Bill",
                    payload.BillId,
                    title,
                    msg,
                    $"MDMS: Overdue Electricity Bill ({periodText})",
                    displayName,
                    msg,
                    $"MDMS: Bill for {periodText} is overdue. Payable incl. late fee: {totalText}.",
                    "MDMS_BILL_OVERDUE");
                return true;
            }
            case "PaymentCompleted":
            {
                var payload = JsonSerializer.Deserialize<PaymentCompletedPayload>(payloadJson, JsonOptions);
                if (payload is null) return false;
                var amountText = FormatAmount(payload.Currency, payload.Amount);
                var receiptPart = string.IsNullOrWhiteSpace(payload.ReceiptNumber)
                    ? string.Empty
                    : $" Receipt: {payload.ReceiptNumber}.";
                var title = "Payment received";
                var msg = $"Payment of {amountText} for Bill #{payload.BillId} succeeded via {payload.Provider}.{receiptPart}";
                content = BuildRendered(
                    "Payment",
                    "PaymentTransaction",
                    payload.PaymentTransactionId,
                    title,
                    msg,
                    $"MDMS: Payment Receipt #{payload.ReceiptNumber ?? payload.PaymentTransactionId.ToString(CultureInfo.InvariantCulture)}",
                    displayName,
                    msg,
                    $"MDMS: Payment of {amountText} for Bill #{payload.BillId} received.{receiptPart}",
                    "MDMS_PAYMENT_SUCCESS");
                return true;
            }
            case "PaymentFailed":
            {
                var payload = JsonSerializer.Deserialize<PaymentFailedPayload>(payloadJson, JsonOptions);
                if (payload is null) return false;
                var amountText = FormatAmount(payload.Currency, payload.Amount);
                var title = "Payment attempt failed";
                var msg = $"Payment attempt of {amountText} for Bill #{payload.BillId} failed. Your bill remains unpaid; you may retry.";
                content = BuildRendered(
                    "Payment",
                    "PaymentTransaction",
                    payload.PaymentTransactionId,
                    title,
                    msg,
                    $"MDMS: Payment Failed for Bill #{payload.BillId}",
                    displayName,
                    msg,
                    $"MDMS: Payment of {amountText} for Bill #{payload.BillId} failed. Please retry.",
                    "MDMS_PAYMENT_FAILED");
                return true;
            }
            case "AlertCreated":
            {
                var payload = JsonSerializer.Deserialize<AlertCreatedPayload>(payloadJson, JsonOptions);
                if (payload is null) return false;
                var ruleLabel = FormatRuleLabel(payload.RuleType);
                var meterPart = payload.MeterId.HasValue ? $"Meter #{payload.MeterId.Value}" : $"Zone #{payload.ZoneId}";
                var metricPart = payload.ObservedValue.HasValue && payload.ThresholdValue.HasValue
                    ? $" (observed {payload.ObservedValue.Value:0.##}, threshold {payload.ThresholdValue.Value:0.##})"
                    : string.Empty;
                var title = isZoneAdminAlertCopy
                    ? $"{payload.Severity} zone alert: {ruleLabel}"
                    : $"Meter alert: {ruleLabel}";
                var msg = $"{ruleLabel} triggered for {meterPart}{metricPart}.";
                content = BuildRendered(
                    "Alert",
                    "Alert",
                    payload.AlertId,
                    title,
                    msg,
                    $"MDMS: {title}",
                    displayName,
                    msg,
                    $"MDMS: {title} on {meterPart}{metricPart}.",
                    "MDMS_ALERT_CREATED");
                return true;
            }
            default:
                return false;
        }
    }

    private static RenderedNotificationContent BuildRendered(
        string notificationType,
        string relatedEntityType,
        long? relatedEntityId,
        string title,
        string message,
        string emailSubject,
        string recipientName,
        string bodyText,
        string smsBody,
        string smsTemplateId)
    {
        var safeTitle = Truncate(title, 200);
        var safeMessage = Truncate(message, 500);
        var safeSms = Truncate(smsBody, SmsOptions.MaxMessageLength);
        var encodedName = WebUtility.HtmlEncode(recipientName);
        var encodedBody = WebUtility.HtmlEncode(bodyText);

        var html = $"""
            <p>Hello {encodedName},</p>
            <p>{encodedBody}</p>
            <p>Sign in to MDMS to view full details.</p>
            """;
        var plain = $"Hello {recipientName},\n\n{bodyText}\n\nSign in to MDMS to view full details.";

        return new RenderedNotificationContent(
            NotificationType: notificationType,
            RelatedEntityType: relatedEntityType,
            RelatedEntityId: relatedEntityId,
            Title: safeTitle,
            Message: safeMessage,
            EmailSubject: Truncate(emailSubject, 200),
            EmailHtmlBody: html,
            EmailPlainTextBody: plain,
            SmsBody: safeSms,
            SmsTemplateId: smsTemplateId);
    }

    private static string FormatAmount(string? currency, decimal amount)
    {
        var code = string.IsNullOrWhiteSpace(currency) ? "INR" : currency.Trim().ToUpperInvariant();
        return $"{code} {amount.ToString("N2", CultureInfo.InvariantCulture)}";
    }

    private static string FormatRuleLabel(string ruleType) => ruleType switch
    {
        "HighConsumption" => "High consumption",
        "LowConsumption" => "Low consumption",
        "AbnormalFrequency" => "Abnormal reading frequency",
        "InactiveMeter" => "Inactive meter",
        _ => string.IsNullOrWhiteSpace(ruleType) ? "Operational alert" : ruleType
    };

    private static string Truncate(string value, int maxLength)
    {
        if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
        {
            return value;
        }

        return maxLength <= 3 ? value[..maxLength] : string.Concat(value[..(maxLength - 3)], "...");
    }
}
