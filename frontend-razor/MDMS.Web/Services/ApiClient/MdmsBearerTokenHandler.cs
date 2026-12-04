using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Extensions.Options;

namespace MDMS.Web.Services.ApiClient;

/// <summary>
/// Attaches the authenticated user's JWT from the protected Razor cookie ticket to outgoing
/// requests targeting the configured trusted MDMS backend, and invalidates the local session on 401.
/// </summary>
public sealed class MdmsBearerTokenHandler(
    IHttpContextAccessor httpContextAccessor,
    IOptions<ApiSettings> apiSettings) : DelegatingHandler
{
    public const string SessionExpiredItemKey = "Mdms.SessionExpired";
    private readonly Uri _trustedBaseUri = new(apiSettings.Value.BaseUrl.TrimEnd('/') + "/");

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        var httpContext = httpContextAccessor.HttpContext;
        if (httpContext is not null &&
            request.RequestUri is not null &&
            IsTrustedBackendUri(request.RequestUri) &&
            httpContext.User.Identity?.IsAuthenticated == true)
        {
            var accessToken = await httpContext.GetTokenAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                "access_token");

            var expiresAtRaw = await httpContext.GetTokenAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                "expires_at");

            var isExpired = DateTimeOffset.TryParse(
                                expiresAtRaw,
                                CultureInfo.InvariantCulture,
                                DateTimeStyles.RoundtripKind,
                                out var expiresAt) &&
                            expiresAt <= DateTimeOffset.UtcNow;

            if (!string.IsNullOrWhiteSpace(accessToken) && !isExpired)
            {
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            }
        }

        var response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode == HttpStatusCode.Unauthorized &&
            httpContext is not null &&
            httpContext.User.Identity?.IsAuthenticated == true &&
            !httpContext.Items.ContainsKey(SessionExpiredItemKey))
        {
            httpContext.Items[SessionExpiredItemKey] = true;
            if (!httpContext.Response.HasStarted)
            {
                await httpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        }

        return response;
    }

    private bool IsTrustedBackendUri(Uri targetUri)
    {
        if (!targetUri.IsAbsoluteUri)
        {
            return true;
        }

        return string.Equals(targetUri.Scheme, _trustedBaseUri.Scheme, StringComparison.OrdinalIgnoreCase) &&
               string.Equals(targetUri.Host, _trustedBaseUri.Host, StringComparison.OrdinalIgnoreCase) &&
               targetUri.Port == _trustedBaseUri.Port;
    }
}
