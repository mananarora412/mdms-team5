using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;

namespace MDMS.Web.Services.ApiClient;

public sealed class AuthApiClient(HttpClient httpClient) : IAuthApiClient
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<ApiReadResult<LoginApiResponse>> LoginAsync(
        LoginApiRequest request,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync("api/auth/login", request, JsonOptions, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<LoginApiResponse>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<LoginApiResponse>(JsonOptions, cancellationToken);
            return value is null
                ? ApiReadResult<LoginApiResponse>.Failure("The authentication service returned an empty response.")
                : ApiReadResult<LoginApiResponse>.Success(value);
        }
        catch (HttpRequestException)
        {
            return ApiReadResult<LoginApiResponse>.Failure(
                "The authentication service could not be reached. Check that the backend API is running and try again.");
        }
        catch (JsonException)
        {
            return ApiReadResult<LoginApiResponse>.Failure(
                "The authentication service returned data in an unexpected format.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiReadResult<LoginApiResponse>.Failure(
                "The authentication request timed out. Try again in a moment.");
        }
    }

    public async Task<ApiReadResult<AuthUserApiResponse>> GetMeAsync(
        string accessToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
        {
            return ApiReadResult<AuthUserApiResponse>.Failure("Authentication token is missing.", StatusCodes.Status401Unauthorized);
        }

        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Get, "api/auth/me");
            message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);

            using var response = await httpClient.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<AuthUserApiResponse>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<AuthUserApiResponse>(JsonOptions, cancellationToken);
            return value is null
                ? ApiReadResult<AuthUserApiResponse>.Failure("The authentication service returned an empty user profile.")
                : ApiReadResult<AuthUserApiResponse>.Success(value);
        }
        catch (HttpRequestException)
        {
            return ApiReadResult<AuthUserApiResponse>.Failure(
                "The authentication service could not be reached.");
        }
        catch (JsonException)
        {
            return ApiReadResult<AuthUserApiResponse>.Failure(
                "The authentication service returned data in an unexpected format.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiReadResult<AuthUserApiResponse>.Failure(
                "The session verification request timed out.");
        }
    }

    public async Task<ApiReadResult<LogoutApiResponse>> LogoutAsync(
        string? accessToken = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var message = new HttpRequestMessage(HttpMethod.Post, "api/auth/logout");
            if (!string.IsNullOrWhiteSpace(accessToken))
            {
                message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }

            using var response = await httpClient.SendAsync(message, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<LogoutApiResponse>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<LogoutApiResponse>(JsonOptions, cancellationToken);
            return value is null
                ? ApiReadResult<LogoutApiResponse>.Success(new LogoutApiResponse("Logged out."))
                : ApiReadResult<LogoutApiResponse>.Success(value);
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException)
        {
            return ApiReadResult<LogoutApiResponse>.Failure("Backend logout did not complete.");
        }
    }

    public Task<ApiReadResult<ForgotPasswordApiResponse>> ForgotPasswordAsync(
        ForgotPasswordApiRequest request,
        CancellationToken cancellationToken = default)
        => PostAuthAsync<ForgotPasswordApiRequest, ForgotPasswordApiResponse>(
            "api/auth/forgot-password",
            request,
            "Unable to process password reset request.",
            cancellationToken);

    public Task<ApiReadResult<PasswordActionApiResponse>> ResetPasswordAsync(
        ResetPasswordApiRequest request,
        CancellationToken cancellationToken = default)
        => PostAuthAsync<ResetPasswordApiRequest, PasswordActionApiResponse>(
            "api/auth/reset-password",
            request,
            "Unable to reset password. The link may be invalid or expired.",
            cancellationToken);

    public Task<ApiReadResult<PasswordActionApiResponse>> SetupPasswordAsync(
        ResetPasswordApiRequest request,
        CancellationToken cancellationToken = default)
        => PostAuthAsync<ResetPasswordApiRequest, PasswordActionApiResponse>(
            "api/auth/setup-password",
            request,
            "Unable to complete account setup. The link may be invalid or expired.",
            cancellationToken);

    private async Task<ApiReadResult<TResponse>> PostAuthAsync<TRequest, TResponse>(
        string route,
        TRequest request,
        string fallbackError,
        CancellationToken cancellationToken)
    {
        try
        {
            using var response = await httpClient.PostAsJsonAsync(route, request, cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return await ApiErrorParser.ParseErrorAsync<TResponse>(response, cancellationToken);
            }

            var value = await response.Content.ReadFromJsonAsync<TResponse>(JsonOptions, cancellationToken);
            return value is null
                ? ApiReadResult<TResponse>.Failure(fallbackError)
                : ApiReadResult<TResponse>.Success(value);
        }
        catch (HttpRequestException)
        {
            return ApiReadResult<TResponse>.Failure("Unable to reach the MDMS authentication service.");
        }
        catch (JsonException)
        {
            return ApiReadResult<TResponse>.Failure("The authentication service returned data in an unexpected format.");
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return ApiReadResult<TResponse>.Failure("The authentication request timed out.");
        }
    }
}
