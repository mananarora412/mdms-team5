using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.Services.Auth;

public interface ICurrentUserAccessor
{
    bool IsAuthenticated { get; }

    int? UserId { get; }

    string? FullName { get; }

    string? Email { get; }

    string? Role { get; }

    int? ZoneId { get; }

    ClientConfigurationApiResponse? ClientConfiguration { get; }

    Task<ClientConfigurationApiResponse> GetClientConfigurationAsync(IMdmsApiClient api, CancellationToken cancellationToken);

    string? ZoneName { get; }

    string? Status { get; }

    AuthUserApiResponse? GetCurrentUser();

    UserApiResponse? ToUserApiResponse();
}
