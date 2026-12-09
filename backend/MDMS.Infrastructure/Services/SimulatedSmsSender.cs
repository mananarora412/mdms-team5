using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Application.Notifications;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Local development and automated testing SMS adapter that validates inputs,
/// performs no external network requests, and always marks results as simulated.
/// </summary>
public sealed class SimulatedSmsSender(
    IOptions<SmsOptions> smsOptionsAccessor,
    ILogger<SimulatedSmsSender> logger) : ISmsSender
{
    public Task<SmsSendResult> SendAsync(
        string phoneNumber,
        string message,
        string? templateId = null,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var options = smsOptionsAccessor.Value;
        if (!string.Equals(options.Provider?.Trim(), SmsProviders.Simulated, StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(
                "SimulatedSmsSender cannot handle configured SMS provider {Provider}.",
                options.Provider);
            return Task.FromResult(SmsSendResult.Failed(
                SmsErrorCodes.UnsupportedProvider,
                $"SMS provider '{options.Provider}' is not supported by SimulatedSmsSender.",
                isRetryable: false));
        }

        if (!IndianPhoneNumberNormalizer.TryNormalize(phoneNumber, out var normalizedPhone, out var phoneError))
        {
            logger.LogWarning(
                "Rejected simulated SMS delivery due to invalid recipient phone number {MaskedPhone}: {Reason}",
                IndianPhoneNumberNormalizer.MaskForLog(phoneNumber),
                phoneError);
            return Task.FromResult(SmsSendResult.Failed(
                SmsErrorCodes.InvalidPhoneNumber,
                phoneError,
                isRetryable: false));
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            logger.LogWarning(
                "Rejected simulated SMS delivery to {MaskedPhone} because message body is empty.",
                IndianPhoneNumberNormalizer.MaskForLog(normalizedPhone));
            return Task.FromResult(SmsSendResult.Failed(
                SmsErrorCodes.EmptyMessage,
                "SMS message body is required.",
                isRetryable: false));
        }

        var trimmedMessage = message.Trim();
        if (trimmedMessage.Length > SmsOptions.MaxMessageLength)
        {
            logger.LogWarning(
                "Rejected simulated SMS delivery to {MaskedPhone} because message length {Length} exceeds {MaxLength}.",
                IndianPhoneNumberNormalizer.MaskForLog(normalizedPhone),
                trimmedMessage.Length,
                SmsOptions.MaxMessageLength);
            return Task.FromResult(SmsSendResult.Failed(
                SmsErrorCodes.MessageTooLong,
                $"SMS message body must not exceed {SmsOptions.MaxMessageLength} characters.",
                isRetryable: false));
        }

        var providerMessageId = $"sim-sms-{Guid.NewGuid():N}";
        var senderId = string.IsNullOrWhiteSpace(options.SenderId) ? "MDMS-SIM" : options.SenderId.Trim();

        logger.LogInformation(
            "Simulated SMS delivery to {MaskedPhone} (TemplateId={TemplateId}, SenderId={SenderId}, MessageId={ProviderMessageId}, Length={MessageLength}). No external SMS was sent.",
            IndianPhoneNumberNormalizer.MaskForLog(normalizedPhone),
            string.IsNullOrWhiteSpace(templateId) ? "(none)" : templateId.Trim(),
            senderId,
            providerMessageId,
            trimmedMessage.Length);

        return Task.FromResult(SmsSendResult.Simulated(providerMessageId));
    }
}
