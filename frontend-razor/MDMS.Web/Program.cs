using System.Globalization;
using MDMS.Web.Services.ApiClient;
using MDMS.Web.Services.Auth;
using MDMS.Web.Services.Navigation;
using MDMS.Web.Services.Formatting;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Localization;
using Microsoft.Extensions.Options;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddLocalization(options => options.ResourcesPath = "Resources");
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var supportedCultures = new[] { new CultureInfo("en"), new CultureInfo("hi"), new CultureInfo("kn") };
    options.DefaultRequestCulture = new RequestCulture("en");
    options.SupportedCultures = supportedCultures;
    options.SupportedUICultures = supportedCultures;
    options.RequestCultureProviders.Clear();
    options.RequestCultureProviders.Add(new CookieRequestCultureProvider
    {
        CookieName = "MDMS.Culture",
    });
});

builder.Services.AddScoped<RoleNavigationNotificationFilter>();
builder.Services.AddControllersWithViews(options =>
{
    options.Filters.AddService<RoleNavigationNotificationFilter>();
})
    .AddViewLocalization();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<EnterpriseFormatting>();

builder.Services
    .AddOptions<ApiSettings>()
    .Bind(builder.Configuration.GetSection(ApiSettings.SectionName))
    .Validate(settings =>
            Uri.TryCreate(settings.BaseUrl, UriKind.Absolute, out var uri) &&
            (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps),
        "ApiSettings:BaseUrl must be an absolute HTTP or HTTPS URI.")
    .ValidateOnStart();

builder.Services.AddScoped<ICurrentUserAccessor, CurrentUserAccessor>();
builder.Services.AddTransient<MdmsBearerTokenHandler>();

builder.Services.AddHttpClient<IAuthApiClient, AuthApiClient>((sp, client) =>
{
    var settings = sp.GetRequiredService<IOptions<ApiSettings>>().Value;
    client.BaseAddress = new Uri(settings.BaseUrl.TrimEnd('/') + "/");
    client.Timeout = TimeSpan.FromSeconds(10);
});

builder.Services.AddHttpClient<IMdmsApiClient, MdmsApiClient>((sp, client) =>
    {
        var settings = sp.GetRequiredService<IOptions<ApiSettings>>().Value;
        client.BaseAddress = new Uri(settings.BaseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(10);
    })
    .AddHttpMessageHandler<MdmsBearerTokenHandler>();

builder.Services
    .AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "MDMS.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = builder.Environment.IsDevelopment()
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;
        options.Cookie.IsEssential = true;

        options.LoginPath = "/login";
        options.LogoutPath = "/logout";
        options.AccessDeniedPath = "/access-denied";
        options.ReturnUrlParameter = "returnUrl";
        options.SlidingExpiration = false;

        options.Events = new CookieAuthenticationEvents
        {
            OnValidatePrincipal = MdmsAuthTicketHelper.ValidateCookiePrincipalAsync,
            OnRedirectToLogin = context =>
            {
                if (context.HttpContext.Items.ContainsKey(MdmsBearerTokenHandler.SessionExpiredItemKey))
                {
                    context.Response.Redirect("/session-expired");
                    return Task.CompletedTask;
                }

                context.Response.Redirect(context.RedirectUri);
                return Task.CompletedTask;
            }
        };
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .RequireRole(MdmsRoles.EnterpriseAdmin, MdmsRoles.ZoneAdmin, MdmsRoles.Consumer)
        .Build();

    options.AddPolicy(MdmsPolicies.EnterpriseAdminOnly, policy =>
        policy.RequireAuthenticatedUser().RequireRole(MdmsRoles.EnterpriseAdmin));

    options.AddPolicy(MdmsPolicies.ZoneAdminOnly, policy =>
        policy.RequireAuthenticatedUser().RequireRole(MdmsRoles.ZoneAdmin));

    options.AddPolicy(MdmsPolicies.ConsumerOnly, policy =>
        policy.RequireAuthenticatedUser().RequireRole(MdmsRoles.Consumer));

    options.AddPolicy(MdmsPolicies.AuthenticatedUser, policy =>
        policy.RequireAuthenticatedUser()
            .RequireRole(MdmsRoles.EnterpriseAdmin, MdmsRoles.ZoneAdmin, MdmsRoles.Consumer));
});

var app = builder.Build();

app.UseExceptionHandler("/error");

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseStaticFiles();
app.UseStatusCodePagesWithReExecute("/status/{0}");
app.UseRouting();
app.UseRequestLocalization();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
