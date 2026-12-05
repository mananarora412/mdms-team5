using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public sealed record ProvisionUserCommand(
    string FullName,
    string Email,
    string? Phone,
    string Role,
    int? ZoneId,
    int ActorUserId,
    string? ClientApp = null,
    bool DeferSetupEmail = false);

public sealed record ProvisionedUserResult(
    UserDto User,
    string EmailDeliveryStatus,
    string? EmailDeliveryMessage);

public interface IAccountProvisioningService
{
    Task<MutationResult<ProvisionedUserResult>> ProvisionUserAsync(
        ProvisionUserCommand command,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ProvisionedUserResult>> ResendSetupLinkAsync(
        int targetUserId,
        int actorUserId,
        string? clientApp = null,
        CancellationToken cancellationToken = default);

    Task<(string DeliveryStatus, string? DeliveryMessage)> DispatchPendingSetupEmailAsync(
        int userId,
        int actorUserId,
        string? clientApp = null,
        CancellationToken cancellationToken = default);
}
