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
        string? accessToken = null,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<ForgotPasswordApiResponse>> ForgotPasswordAsync(
        ForgotPasswordApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PasswordActionApiResponse>> ResetPasswordAsync(
        ResetPasswordApiRequest request,
        CancellationToken cancellationToken = default);

    Task<ApiReadResult<PasswordActionApiResponse>> SetupPasswordAsync(
        ResetPasswordApiRequest request,
        CancellationToken cancellationToken = default);
}
