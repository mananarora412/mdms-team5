using System.Globalization;
using System.Security.Claims;
using MDMS.Web.Services.ApiClient;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace MDMS.Web.Services.Auth;

public static class MdmsAuthTicketHelper
{
    public static ClaimsPrincipal BuildPrincipal(AuthUserApiResponse user)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.UserId.ToString(CultureInfo.InvariantCulture)),
            new(ClaimTypes.Name, user.FullName),
            new(ClaimTypes.Email, user.Email),
            new(ClaimTypes.Role, user.Role),
            new(MdmsClaimTypes.Status, user.Status),
        };

        if (user.ZoneId is int zoneId)
        {
            claims.Add(new Claim(MdmsClaimTypes.ZoneId, zoneId.ToString(CultureInfo.InvariantCulture)));
        }

        if (!string.IsNullOrWhiteSpace(user.ZoneName))
        {
            claims.Add(new Claim(MdmsClaimTypes.ZoneName, user.ZoneName));
        }

        if (user.AutoLogoutMinutes is int autoLogoutMinutes && autoLogoutMinutes > 0)
        {
            claims.Add(new Claim(MdmsClaimTypes.AutoLogoutMinutes, autoLogoutMinutes.ToString(CultureInfo.InvariantCulture)));
        }

        if (!string.IsNullOrWhiteSpace(user.PreferredTheme))
        {
            claims.Add(new Claim(MdmsClaimTypes.PreferredTheme, user.PreferredTheme));
        }

        if (!string.IsNullOrWhiteSpace(user.PreferredLanguage))
        {
            claims.Add(new Claim(MdmsClaimTypes.PreferredLanguage, user.PreferredLanguage));
        }

        foreach (var permission in user.EffectivePermissions ?? new Dictionary<string, bool>())
        {
            if (permission.Value)
                claims.Add(new Claim(MdmsClaimTypes.EffectivePermission, permission.Key));
        }

        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return new ClaimsPrincipal(identity);
    }

    public static AuthenticationProperties BuildProperties(
        LoginApiResponse loginResponse,
        bool rememberMe)
        => BuildProperties(loginResponse.AccessToken, loginResponse.ExpiresAtUtc, rememberMe);

    public static AuthenticationProperties BuildProperties(
        string accessToken,
        DateTime expiresAtUtc,
        bool rememberMe)
    {
        expiresAtUtc = expiresAtUtc.Kind == DateTimeKind.Utc
            ? expiresAtUtc
            : DateTime.SpecifyKind(expiresAtUtc, DateTimeKind.Utc);

        var properties = new AuthenticationProperties
        {
            IsPersistent = rememberMe,
            AllowRefresh = false,
            ExpiresUtc = new DateTimeOffset(expiresAtUtc),
        };

        properties.StoreTokens(
        [
            new AuthenticationToken
            {
                Name = "access_token",
                Value = accessToken,
            },
            new AuthenticationToken
            {
                Name = "expires_at",
                Value = expiresAtUtc.ToString("O", CultureInfo.InvariantCulture),
            },
        ]);

        return properties;
    }

    public static async Task ValidateCookiePrincipalAsync(CookieValidatePrincipalContext context)
    {
        var accessToken = context.Properties.GetTokenValue("access_token");
        var expiresAtRaw = context.Properties.GetTokenValue("expires_at");

        if (string.IsNullOrWhiteSpace(accessToken) ||
            !DateTimeOffset.TryParse(expiresAtRaw, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var expiresAt) ||
            expiresAt <= DateTimeOffset.UtcNow)
        {
            await RejectSessionAsync(context);
            return;
        }

        var authApiClient = context.HttpContext.RequestServices.GetRequiredService<IAuthApiClient>();
        var meResult = await authApiClient.GetMeAsync(accessToken, context.HttpContext.RequestAborted);

        if (meResult.IsUnauthorized || meResult.IsForbidden)
        {
            await RejectSessionAsync(context);
            return;
        }

        if (!meResult.IsSuccess || meResult.Value is null)
        {
            // Transient backend unavailability: keep the unexpired ticket and let page-level API calls report the error.
            return;
        }

        var currentUser = meResult.Value;
        if (!string.Equals(currentUser.Status, "Active", StringComparison.OrdinalIgnoreCase) ||
            !MdmsRoles.IsValid(currentUser.Role))
        {
            await RejectSessionAsync(context);
            return;
        }

        var currentPrincipal = context.Principal;
        var currentRole = currentPrincipal?.FindFirstValue(ClaimTypes.Role);
        var currentZoneId = currentPrincipal?.FindFirstValue(MdmsClaimTypes.ZoneId);
        var currentZoneName = currentPrincipal?.FindFirstValue(MdmsClaimTypes.ZoneName);
        var currentName = currentPrincipal?.FindFirstValue(ClaimTypes.Name);
        var currentEmail = currentPrincipal?.FindFirstValue(ClaimTypes.Email);
        var currentAutoLogout = currentPrincipal?.FindFirstValue(MdmsClaimTypes.AutoLogoutMinutes);
        var currentTheme = currentPrincipal?.FindFirstValue(MdmsClaimTypes.PreferredTheme);
        var currentLanguage = currentPrincipal?.FindFirstValue(MdmsClaimTypes.PreferredLanguage);
        var currentPermissions = currentPrincipal?.Claims.Where(c => c.Type == MdmsClaimTypes.EffectivePermission)
            .Select(c => c.Value).Order(StringComparer.Ordinal).ToArray() ?? [];
        var nextPermissions = (currentUser.EffectivePermissions ?? new Dictionary<string, bool>())
            .Where(pair => pair.Value).Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray();

        var nextZoneId = currentUser.ZoneId?.ToString(CultureInfo.InvariantCulture);
        var nextAutoLogout = currentUser.AutoLogoutMinutes is > 0
            ? currentUser.AutoLogoutMinutes.Value.ToString(CultureInfo.InvariantCulture)
            : null;

        if (!string.Equals(currentRole, currentUser.Role, StringComparison.Ordinal) ||
            !string.Equals(currentZoneId, nextZoneId, StringComparison.Ordinal) ||
            !string.Equals(currentAutoLogout, nextAutoLogout, StringComparison.Ordinal) ||
            !string.Equals(currentTheme, currentUser.PreferredTheme, StringComparison.Ordinal) ||
            !string.Equals(currentLanguage, currentUser.PreferredLanguage, StringComparison.Ordinal) ||
            !currentPermissions.SequenceEqual(nextPermissions, StringComparer.Ordinal) ||
            !string.Equals(currentZoneName, currentUser.ZoneName, StringComparison.Ordinal) ||
            !string.Equals(currentName, currentUser.FullName, StringComparison.Ordinal) ||
            !string.Equals(currentEmail, currentUser.Email, StringComparison.Ordinal))
        {
            context.ReplacePrincipal(BuildPrincipal(currentUser));
            context.ShouldRenew = true;
        }
    }

    private static async Task RejectSessionAsync(CookieValidatePrincipalContext context)
    {
        context.HttpContext.Items[MdmsBearerTokenHandler.SessionExpiredItemKey] = true;
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }
}
