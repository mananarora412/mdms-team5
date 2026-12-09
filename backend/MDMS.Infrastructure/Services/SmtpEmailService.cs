using System.Net;
using System.Net.Mail;
using System.Net.Mime;
using System.Text;
using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace MDMS.Infrastructure.Services;

public sealed class SmtpEmailService(
    IOptions<SmtpOptions> smtpOptionsAccessor,
    IHostEnvironment hostEnvironment,
    ILogger<SmtpEmailService> logger) : IEmailService, INotificationEmailSender
{
    public Task<EmailSendResult> SendAccountSetupEmailAsync(
        string recipientEmail,
        string recipientName,
        string setupUrl,
        CancellationToken cancellationToken = default)
    {
        var subject = "Complete your MDMS account setup";
        var htmlBody = $"""
            <p>Hello {WebUtility.HtmlEncode(recipientName)},</p>
            <p>An MDMS account has been created for you. Use the secure, single-use link below to set your password and activate your account:</p>
            <p><a href="{WebUtility.HtmlEncode(setupUrl)}">Set up your MDMS password</a></p>
            <p>This link expires in 24 hours and can only be used once. If you did not expect this invitation, please contact your administrator.</p>
            """;

        return SendAsync(recipientEmail, recipientName, subject, htmlBody, plainTextBody: null, "AccountSetup", cancellationToken);
    }

    public Task<EmailSendResult> SendPasswordResetEmailAsync(
        string recipientEmail,
        string recipientName,
        string resetUrl,
        CancellationToken cancellationToken = default)
    {
        var subject = "Reset your MDMS password";
        var htmlBody = $"""
            <p>Hello {WebUtility.HtmlEncode(recipientName)},</p>
            <p>A password reset was requested for your MDMS account. Use the secure, single-use link below to choose a new password:</p>
            <p><a href="{WebUtility.HtmlEncode(resetUrl)}">Reset your MDMS password</a></p>
            <p>This link expires in 24 hours and can only be used once. If you did not request a password reset, you can safely ignore this email.</p>
            """;

        return SendAsync(recipientEmail, recipientName, subject, htmlBody, plainTextBody: null, "PasswordReset", cancellationToken);
    }

    public Task<EmailSendResult> SendNotificationEmailAsync(
        string recipientEmail,
        string recipientName,
        string subject,
        string htmlBody,
        string plainTextBody,
        CancellationToken cancellationToken = default)
        => SendAsync(recipientEmail, recipientName, subject, htmlBody, plainTextBody, "Notification", cancellationToken);

    private async Task<EmailSendResult> SendAsync(
        string recipientEmail,
        string recipientName,
        string subject,
        string htmlBody,
        string? plainTextBody,
        string emailType,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var options = smtpOptionsAccessor.Value;
        if (!options.IsConfigured)
        {
            if (hostEnvironment.IsDevelopment())
            {
                logger.LogInformation(
                    "SMTP is not configured in Development; simulated {EmailType} email delivery for {RecipientEmail}.",
                    emailType,
                    recipientEmail);
                return new EmailSendResult(
                    Succeeded: true,
                    DeliveryStatus: EmailDeliveryStatuses.SimulatedInDevelopment,
                    ErrorMessage: "SMTP is not configured; email delivery was simulated in Development.");
            }

            logger.LogWarning(
                "SMTP is not configured; cannot deliver {EmailType} email to {RecipientEmail}.",
                emailType,
                recipientEmail);
            return new EmailSendResult(
                Succeeded: false,
                DeliveryStatus: EmailDeliveryStatuses.Failed,
                ErrorMessage: "SMTP email delivery is not configured.");
        }

        try
        {
            using var message = new MailMessage
            {
                From = new MailAddress(options.SenderEmail, string.IsNullOrWhiteSpace(options.SenderName) ? "MDMS" : options.SenderName),
                Subject = subject,
                Body = !string.IsNullOrWhiteSpace(plainTextBody) ? plainTextBody : htmlBody,
                IsBodyHtml = string.IsNullOrWhiteSpace(plainTextBody)
            };
            message.To.Add(new MailAddress(recipientEmail, recipientName));

            if (!string.IsNullOrWhiteSpace(plainTextBody))
            {
                message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                    plainTextBody,
                    Encoding.UTF8,
                    MediaTypeNames.Text.Plain));
                message.AlternateViews.Add(AlternateView.CreateAlternateViewFromString(
                    htmlBody,
                    Encoding.UTF8,
                    MediaTypeNames.Text.Html));
            }

            using var client = new SmtpClient(options.Host, options.Port)
            {
                EnableSsl = options.UseSsl,
                DeliveryMethod = SmtpDeliveryMethod.Network,
                UseDefaultCredentials = false
            };

            if (!string.IsNullOrWhiteSpace(options.Username))
            {
                client.Credentials = new NetworkCredential(options.Username, options.Password);
            }

            await client.SendMailAsync(message, cancellationToken);

            logger.LogInformation(
                "Delivered {EmailType} email to {RecipientEmail} via {SmtpHost}:{SmtpPort}.",
                emailType,
                recipientEmail,
                options.Host,
                options.Port);

            return new EmailSendResult(
                Succeeded: true,
                DeliveryStatus: EmailDeliveryStatuses.Sent);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(
                ex,
                "Failed to deliver {EmailType} email to {RecipientEmail} via {SmtpHost}:{SmtpPort}.",
                emailType,
                recipientEmail,
                options.Host,
                options.Port);

            return new EmailSendResult(
                Succeeded: false,
                DeliveryStatus: EmailDeliveryStatuses.Failed,
                ErrorMessage: "Email delivery failed. You can retry sending the link without recreating the account.");
        }
    }
}
