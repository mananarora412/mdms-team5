namespace MDMS.Web.Services.ApiClient;

public interface IAuthApiClient
{
    Task<ApiReadResult<LoginApiResponse>> LoginAsync(
        LoginApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<AuthUserApiResponse>> GetMeAsync(
        string accessToken,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<LogoutApiResponse>> LogoutAsync(
        CancellationToken cancellationToken = default);
}
