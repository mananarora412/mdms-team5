using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace MDMS.Web.Controllers;

/// <summary>
/// Same-origin authenticated endpoint that provides the short-lived API access token
/// in-memory to the Razor SignalR browser client without embedding JWTs in HTML markup.
/// </summary>
[Authorize(Policy = MdmsPolicies.AuthenticatedUser)]
public sealed class RealtimeController(
    IOptions<ApiSettings> apiSettings,
    IConfiguration configuration) : Controller
{
    [HttpGet("/realtime/access-token")]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> AccessToken()
    {
        var authResult = await HttpContext.AuthenticateAsync(CookieAuthenticationDefaults.AuthenticationScheme);
        if (!authResult.Succeeded || authResult.Properties is null)
        {
            return Unauthorized();
        }

        var accessToken = authResult.Properties.GetTokenValue("access_token");
        var expiresAtRaw = authResult.Properties.GetTokenValue("expires_at");

        if (string.IsNullOrWhiteSpace(accessToken) ||
            !DateTimeOffset.TryParse(expiresAtRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt) ||
            expiresAt <= DateTimeOffset.UtcNow)
        {
            return Unauthorized();
        }

        Response.Headers.CacheControl = "no-store, no-cache";
        Response.Headers.Pragma = "no-cache";

        var baseUrl = apiSettings.Value.BaseUrl.TrimEnd('/');
        var hubPath = (configuration["SignalR:HubPath"] ?? "/hubs/mdms").Trim();
        if (!hubPath.StartsWith('/'))
        {
            hubPath = "/" + hubPath;
        }

        var pollSeconds = configuration.GetValue<int?>("SignalR:PollingFallbackIntervalSeconds") ?? 10;
        pollSeconds = Math.Clamp(pollSeconds, 5, 120);

        return Ok(new
        {
            hubUrl = $"{baseUrl}{hubPath}",
            accessToken,
            expiresAtUtc = expiresAt.UtcDateTime.ToString("O", CultureInfo.InvariantCulture),
            pollingFallbackIntervalSeconds = pollSeconds,
        });
    }
}
