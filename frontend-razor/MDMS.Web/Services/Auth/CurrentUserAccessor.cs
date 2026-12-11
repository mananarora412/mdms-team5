using System.Globalization;
using System.Security.Claims;
using MDMS.Web.Services.ApiClient;

namespace MDMS.Web.Services.Auth;

public sealed class CurrentUserAccessor(IHttpContextAccessor httpContextAccessor) : ICurrentUserAccessor
{
    public ClientConfigurationApiResponse? ClientConfiguration
    {
        get => httpContextAccessor.HttpContext?.Items["Mdms.ClientConfiguration"] as ClientConfigurationApiResponse;
        set { if (httpContextAccessor.HttpContext is { } context) context.Items["Mdms.ClientConfiguration"] = value; }
    }

    public async Task<ClientConfigurationApiResponse> GetClientConfigurationAsync(IMdmsApiClient api, CancellationToken cancellationToken)
    {
        if (ClientConfiguration is { } cached) return cached;
        var result = await api.GetClientConfigurationAsync(cancellationToken);
        var value = result.IsSuccess && result.Value is not null
            ? result.Value
            : new ClientConfigurationApiResponse(15, "Asia/Kolkata", "INR", "dd/MM/yyyy", "English");
        ClientConfiguration = value;
        return value;
    }
    private ClaimsPrincipal? Principal => httpContextAccessor.HttpContext?.User;

    public bool IsAuthenticated =>
        Principal?.Identity?.IsAuthenticated == true &&
        UserId is > 0 &&
        MdmsRoles.IsValid(Role);

    public int? UserId
    {
        get
        {
            var raw = Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0
                ? id
                : null;
        }
    }

    public string? FullName => Principal?.FindFirstValue(ClaimTypes.Name);

    public string? Email => Principal?.FindFirstValue(ClaimTypes.Email);

    public string? Role => Principal?.FindFirstValue(ClaimTypes.Role);

    public int? ZoneId
    {
        get
        {
            var raw = Principal?.FindFirstValue(MdmsClaimTypes.ZoneId);
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id) && id > 0
                ? id
                : null;
        }
    }

    public string? ZoneName => Principal?.FindFirstValue(MdmsClaimTypes.ZoneName);

    public string? Status => Principal?.FindFirstValue(MdmsClaimTypes.Status);

    public int? AutoLogoutMinutes
    {
        get
        {
            var raw = Principal?.FindFirstValue(MdmsClaimTypes.AutoLogoutMinutes);
            return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var mins) && mins > 0
                ? mins
                : null;
        }
    }

    public string? PreferredTheme => Principal?.FindFirstValue(MdmsClaimTypes.PreferredTheme);

    public string? PreferredLanguage => Principal?.FindFirstValue(MdmsClaimTypes.PreferredLanguage);

    public AuthUserApiResponse? GetCurrentUser()
    {
        if (!IsAuthenticated || UserId is not int userId || Role is not string role)
        {
            return null;
        }

        return new AuthUserApiResponse(
            userId,
            FullName ?? string.Empty,
            Email ?? string.Empty,
            role,
            ZoneId,
            ZoneName,
            Status ?? "Active",
            AutoLogoutMinutes,
            PreferredTheme,
            PreferredLanguage,
            Principal!.Claims.Where(c => c.Type == MdmsClaimTypes.EffectivePermission)
                .ToDictionary(c => c.Value, _ => true, StringComparer.Ordinal));
    }

    public UserApiResponse? ToUserApiResponse()
    {
        var current = GetCurrentUser();
        if (current is null)
        {
            return null;
        }

        return new UserApiResponse(
            current.UserId,
            current.FullName,
            current.Email,
            Phone: null,
            current.Role,
            current.Status,
            current.ZoneId,
            CreatedAt: null);
    }
}
