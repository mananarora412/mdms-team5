namespace MDMS.Application.Interfaces;

public static class EmailDeliveryStatuses
{
    public const string Sent = "Sent";
    public const string SimulatedInDevelopment = "SimulatedInDevelopment";
    public const string Failed = "Failed";
}

public sealed record EmailSendResult(
    bool Succeeded,
    string DeliveryStatus,
    string? ErrorMessage = null);

public interface IEmailService
{
    Task<EmailSendResult> SendAccountSetupEmailAsync(
        string recipientEmail,
        string recipientName,
        string setupUrl,
        CancellationToken cancellationToken = default);

    Task<EmailSendResult> SendPasswordResetEmailAsync(
        string recipientEmail,
        string recipientName,
        string resetUrl,
        CancellationToken cancellationToken = default);
}
