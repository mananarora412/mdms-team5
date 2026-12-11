extern alias RazorWeb;

using System.Security.Claims;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using RazorAccountController = RazorWeb::MDMS.Web.Controllers.AccountController;
using RazorAuthApiClient = RazorWeb::MDMS.Web.Services.ApiClient.AuthApiClient;
using RazorAuthUserApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.AuthUserApiResponse;
using RazorLogoutApiResponse = RazorWeb::MDMS.Web.Services.ApiClient.LogoutApiResponse;
using RazorMdmsAuthTicketHelper = RazorWeb::MDMS.Web.Services.Auth.MdmsAuthTicketHelper;

namespace MDMS.Tests;

public sealed class RazorAuthApiClientTests
{
    [Fact]
    public void AuthTicket_CarriesOnlyGrantedEffectivePermissions()
    {
        var principal = RazorMdmsAuthTicketHelper.BuildPrincipal(new RazorAuthUserApiResponse(
            42, "Consumer", "consumer@test.local", "Consumer", null, null, "Active",
            EffectivePermissions: new Dictionary<string, bool>
            {
                ["payments.receipt.download"] = true,
                ["payments.history.view"] = false,
            }));

        var permissions = principal.Claims
            .Where(claim => claim.Type == RazorWeb::MDMS.Web.Services.Auth.MdmsClaimTypes.EffectivePermission)
            .Select(claim => claim.Value)
            .ToArray();

        Assert.Equal(["payments.receipt.download"], permissions);
    }

    [Fact]
    public async Task LogoutAsync_ForwardsOptionalBearerTokenOnlyInAuthorizationHeader()
    {
        const string accessToken = "test-access-token";
        var handler = new CaptureRequestHandler();
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://mdms-api.test/")
        };
        var client = new RazorAuthApiClient(httpClient);

        await client.LogoutAsync(accessToken);

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Equal("api/auth/logout", handler.RequestUri?.AbsolutePath.TrimStart('/'));
        Assert.Equal("Bearer", handler.AuthorizationScheme);
        Assert.Equal(accessToken, handler.AuthorizationParameter);
        Assert.True(string.IsNullOrEmpty(handler.Query));
        Assert.Null(handler.Body);
    }

    [Fact]
    public async Task LogoutAsync_WithoutTokenRemainsAnonymous()
    {
        var handler = new CaptureRequestHandler();
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://mdms-api.test/")
        };
        var client = new RazorAuthApiClient(httpClient);

        await client.LogoutAsync();

        Assert.Equal(HttpMethod.Post, handler.Method);
        Assert.Null(handler.AuthorizationScheme);
        Assert.True(string.IsNullOrEmpty(handler.Query));
        Assert.Null(handler.Body);
    }

    [Fact]
    public async Task RazorLogout_ForwardsProtectedTicketToken_AndSignsOutWhenBackendFails()
    {
        const string accessToken = "ticket-access-token";
        var properties = new AuthenticationProperties();
        properties.StoreTokens(
        [
            new AuthenticationToken { Name = "access_token", Value = accessToken },
            new AuthenticationToken { Name = "expires_at", Value = DateTimeOffset.UtcNow.AddMinutes(2).ToString("O") }
        ]);
        var authenticationService = new StubAuthenticationService(properties);
        var services = new ServiceCollection()
            .AddSingleton<IAuthenticationService>(authenticationService)
            .BuildServiceProvider();
        var httpContext = new DefaultHttpContext { RequestServices = services };
        var handler = new CaptureRequestHandler(HttpStatusCode.ServiceUnavailable);
        using var httpClient = new HttpClient(handler)
        {
            BaseAddress = new Uri("https://mdms-api.test/")
        };
        var controller = new RazorAccountController(
            new RazorAuthApiClient(httpClient),
            mdmsApiClient: null!,
            currentUserAccessor: null!,
            L: null!)
        {
            ControllerContext = new ControllerContext { HttpContext = httpContext },
            Url = new StubUrlHelper(new ActionContext(httpContext, new RouteData(), new ActionDescriptor()))
        };

        var result = await controller.Logout();

        Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Bearer", handler.AuthorizationScheme);
        Assert.Equal(accessToken, handler.AuthorizationParameter);
        Assert.True(authenticationService.SignOutCalled);
        Assert.Contains("MDMS.Culture", httpContext.Response.Headers.SetCookie.ToString(), StringComparison.Ordinal);
    }

    private sealed class CaptureRequestHandler(HttpStatusCode statusCode = HttpStatusCode.OK) : HttpMessageHandler
    {
        public HttpMethod? Method { get; private set; }
        public Uri? RequestUri { get; private set; }
        public string? AuthorizationScheme { get; private set; }
        public string? AuthorizationParameter { get; private set; }
        public string? Query { get; private set; }
        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request,
            CancellationToken cancellationToken)
        {
            Method = request.Method;
            RequestUri = request.RequestUri;
            AuthorizationScheme = request.Headers.Authorization?.Scheme;
            AuthorizationParameter = request.Headers.Authorization?.Parameter;
            Query = request.RequestUri?.Query;
            Body = request.Content is null
                ? null
                : await request.Content.ReadAsStringAsync(cancellationToken);

            return new HttpResponseMessage(statusCode)
            {
                Content = JsonContent.Create(new RazorLogoutApiResponse("Logged out."))
            };
        }
    }

    private sealed class StubAuthenticationService(AuthenticationProperties properties) : IAuthenticationService
    {
        public bool SignOutCalled { get; private set; }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme)
            => Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(
                new ClaimsPrincipal(new ClaimsIdentity()),
                properties,
                scheme ?? CookieAuthenticationDefaults.AuthenticationScheme)));

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => Task.CompletedTask;

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            => Task.CompletedTask;

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties)
            => Task.CompletedTask;

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? signOutProperties)
        {
            SignOutCalled = true;
            return Task.CompletedTask;
        }
    }

    private sealed class StubUrlHelper(ActionContext actionContext) : IUrlHelper
    {
        public ActionContext ActionContext { get; } = actionContext;
        public string? Action(UrlActionContext actionContext) => "/login";
        public string? Content(string? contentPath) => contentPath;
        public bool IsLocalUrl(string? url) => true;
        public string? Link(string? routeName, object? values) => null;
        public string? RouteUrl(UrlRouteContext routeContext) => "/login";
    }
}
