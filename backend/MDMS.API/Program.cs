using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using MDMS.API.Configuration;
using MDMS.API.Controllers;
using MDMS.API.Middleware;
using MDMS.Application.Configuration;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;

var builder = WebApplication.CreateBuilder(args);

const string FrontendCorsPolicy = "MdmsFrontendCors";

builder.Services.AddControllers();
builder.Services.AddInfrastructure(builder.Configuration);

builder.Services.AddProblemDetails(options =>
{
    options.CustomizeProblemDetails = context =>
    {
        context.ProblemDetails.Extensions["traceId"] = context.HttpContext.TraceIdentifier;
    };
});

builder.Services
    .AddOptions<CorsOptions>()
    .Bind(builder.Configuration.GetSection(CorsOptions.SectionName))
    .Validate(
        options => CorsOptions.TryValidate(options, builder.Environment.IsDevelopment(), out _),
        "Cors:AllowedOrigins must be configured with valid non-wildcard HTTP/HTTPS origins.")
    .ValidateOnStart();

builder.Services
    .AddOptions<JwtOptions>()
    .Bind(builder.Configuration.GetSection(JwtOptions.SectionName))
    .Validate(
        options => JwtOptions.TryValidateRequired(options, out _),
        "Jwt configuration is invalid. Ensure Jwt:Issuer, Jwt:Audience, Jwt:SigningKey (at least 32 characters), and Jwt:AccessTokenLifetimeMinutes (> 0) are configured.")
    .ValidateOnStart();

builder.Services
    .AddOptions<SmtpOptions>()
    .Bind(builder.Configuration.GetSection(SmtpOptions.SectionName))
    .Validate(
        options => SmtpOptions.TryValidateBaseline(options, out _),
        "Smtp configuration is invalid. Ensure Smtp:Port is between 1 and 65535.")
    .ValidateOnStart();

builder.Services
    .AddOptions<FrontendUrlOptions>()
    .Bind(builder.Configuration.GetSection(FrontendUrlOptions.SectionName))
    .ValidateOnStart();

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer();

builder.Services
    .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((jwtBearerOptions, jwtOptionsAccessor) =>
    {
        var jwtOptions = jwtOptionsAccessor.Value;
        jwtBearerOptions.MapInboundClaims = false;
        jwtBearerOptions.RequireHttpsMetadata = !builder.Environment.IsDevelopment();
        jwtBearerOptions.SaveToken = false;
        jwtBearerOptions.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtOptions.SigningKey)),
            ValidateIssuer = true,
            ValidIssuer = jwtOptions.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtOptions.Audience,
            ValidateLifetime = true,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ClockSkew = TimeSpan.FromSeconds(30),
            NameClaimType = JwtRegisteredClaimNames.Sub,
            RoleClaimType = "role"
        };

        jwtBearerOptions.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var sub = context.Principal?.FindFirstValue(JwtRegisteredClaimNames.Sub);
                var tokenRole = context.Principal?.FindFirstValue("role");
                if (!int.TryParse(sub, NumberStyles.Integer, CultureInfo.InvariantCulture, out var userId) ||
                    userId <= 0 ||
                    !MdmsRoles.IsValid(tokenRole))
                {
                    context.Fail("Token is missing required identity claims.");
                    return;
                }

                var tokenSst = context.Principal?.FindFirstValue("sst");
                var currentUserService = context.HttpContext.RequestServices.GetRequiredService<CurrentUserService>();
                var resolution = await currentUserService.ResolveAndCacheAsync(
                    userId,
                    tokenSst,
                    context.HttpContext.RequestAborted);

                switch (resolution.Outcome)
                {
                    case CurrentUserValidationOutcome.AccountNotFound:
                        context.Fail("account_not_found");
                        return;
                    case CurrentUserValidationOutcome.AccountInactive:
                        context.Fail("account_inactive");
                        return;
                    case CurrentUserValidationOutcome.SecurityStampMismatch:
                        context.Fail("token_revoked");
                        return;
                    case CurrentUserValidationOutcome.InvalidRoleAssignment:
                    case CurrentUserValidationOutcome.ZoneAssignmentMissing:
                        if (context.Principal?.Identity is ClaimsIdentity invalidIdentity)
                        {
                            foreach (var claim in invalidIdentity.FindAll("role").ToList())
                            {
                                invalidIdentity.RemoveClaim(claim);
                            }
                        }
                        return;
                    case CurrentUserValidationOutcome.Valid when resolution.Context is not null:
                        if (context.Principal?.Identity is ClaimsIdentity validIdentity)
                        {
                            foreach (var claim in validIdentity.FindAll("role").ToList())
                            {
                                validIdentity.RemoveClaim(claim);
                            }
                            validIdentity.AddClaim(new Claim("role", resolution.Context.Role));
                        }
                        return;
                }
            },
            OnChallenge = async context =>
            {
                if (context.Response.HasStarted)
                {
                    return;
                }

                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;

                var failureReason = context.AuthenticateFailure?.Message;
                var (errorCode, title, detail) = failureReason switch
                {
                    "account_not_found" => (
                        "account_not_found",
                        "Session invalid.",
                        "The authenticated user account no longer exists."),
                    "account_inactive" => (
                        "account_inactive",
                        "Account inactive.",
                        "Your account is not active."),
                    _ => (
                        "unauthorized",
                        "Authentication required.",
                        "A valid Bearer token is required to access this resource.")
                };

                var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
                var problem = factory.CreateProblemDetails(
                    context.HttpContext,
                    statusCode: StatusCodes.Status401Unauthorized,
                    title: title,
                    detail: detail,
                    instance: context.HttpContext.Request.Path);
                problem.Extensions["errorCode"] = errorCode;

                var problemDetailsService = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problemDetailsService.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = problem
                });
            },
            OnForbidden = async context =>
            {
                if (context.Response.HasStarted)
                {
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status403Forbidden;

                var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
                var problem = factory.CreateProblemDetails(
                    context.HttpContext,
                    statusCode: StatusCodes.Status403Forbidden,
                    title: "Access denied.",
                    detail: "You do not have permission to access this resource.",
                    instance: context.HttpContext.Request.Path);
                problem.Extensions["errorCode"] = "forbidden";

                var problemDetailsService = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
                await problemDetailsService.WriteAsync(new ProblemDetailsContext
                {
                    HttpContext = context.HttpContext,
                    ProblemDetails = problem
                });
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
        policy.RequireAuthenticatedUser()
              .RequireRole(MdmsRoles.EnterpriseAdmin));

    options.AddPolicy(MdmsPolicies.AdminOrZoneAdmin, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(MdmsRoles.EnterpriseAdmin, MdmsRoles.ZoneAdmin));

    options.AddPolicy(MdmsPolicies.ConsumerOnly, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(MdmsRoles.Consumer));

    options.AddPolicy(MdmsPolicies.AuthenticatedUser, policy =>
        policy.RequireAuthenticatedUser()
              .RequireRole(MdmsRoles.EnterpriseAdmin, MdmsRoles.ZoneAdmin, MdmsRoles.Consumer));
});

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = async (context, cancellationToken) =>
    {
        if (context.HttpContext.Response.HasStarted)
        {
            return;
        }

        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
        {
            context.HttpContext.Response.Headers.RetryAfter =
                Math.Ceiling(retryAfter.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        }

        context.HttpContext.Response.StatusCode = StatusCodes.Status429TooManyRequests;
        var factory = context.HttpContext.RequestServices.GetRequiredService<ProblemDetailsFactory>();
        var problem = factory.CreateProblemDetails(
            context.HttpContext,
            statusCode: StatusCodes.Status429TooManyRequests,
            title: "Too many login attempts.",
            detail: "Too many login attempts were received. Please wait and try again.",
            instance: context.HttpContext.Request.Path);
        problem.Extensions["errorCode"] = "rate_limit_exceeded";

        var problemDetailsService = context.HttpContext.RequestServices.GetRequiredService<IProblemDetailsService>();
        await problemDetailsService.WriteAsync(new ProblemDetailsContext
        {
            HttpContext = context.HttpContext,
            ProblemDetails = problem
        });
    };
});

builder.Services
    .AddOptions<RateLimiterOptions>()
    .Configure<IConfiguration>((options, configuration) =>
    {
        var loginPermitLimit = configuration.GetValue<int?>("AuthRateLimiting:LoginPermitLimit") ?? 10;
        var loginWindowSeconds = configuration.GetValue<int?>("AuthRateLimiting:LoginWindowSeconds") ?? 60;

        options.AddPolicy(AuthController.LoginRateLimitPolicy, httpContext =>
            RateLimitPartition.GetFixedWindowLimiter(
                partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                factory: _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = Math.Max(1, loginPermitLimit),
                    Window = TimeSpan.FromSeconds(Math.Max(1, loginWindowSeconds)),
                    QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                    QueueLimit = 0,
                    AutoReplenishment = true
                }));
    });

var corsOrigins = builder.Configuration
    .GetSection(CorsOptions.SectionName)
    .Get<CorsOptions>()?.AllowedOrigins ?? [];

builder.Services.AddCors(options =>
{
    options.AddPolicy(FrontendCorsPolicy, policy =>
    {
        if (corsOrigins.Length > 0)
        {
            policy.WithOrigins(corsOrigins)
                .WithMethods("GET", "POST", "PUT", "PATCH", "DELETE", "OPTIONS")
                .WithHeaders("Content-Type", "Authorization", "Accept", "X-Requested-With")
                .WithExposedHeaders("Content-Disposition");
        }
    });
});

builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((document, _, _) =>
    {
        document.Info.Title = "MDMS API";
        document.Info.Version = "v1";
        document.Info.Description =
            "Shared ASP.NET Core Web API for MDMS. All business endpoints require JWT Bearer authentication " +
            "and enforce database-backed role and resource-scope authorization. Anonymous access is limited to " +
            "POST /api/auth/login and POST /api/auth/logout.";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Name = "Authorization",
            Description = "JWT Bearer access token returned by POST /api/auth/login."
        };

        return Task.CompletedTask;
    });

    options.AddOperationTransformer((operation, context, _) =>
    {
        var metadata = context.Description.ActionDescriptor.EndpointMetadata;
        var hasAllowAnonymous = metadata.OfType<IAllowAnonymous>().Any();

        if (!hasAllowAnonymous)
        {
            operation.Security ??= [];
            operation.Security.Add(new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", context.Document)] = []
            });
        }

        return Task.CompletedTask;
    });
});

var app = builder.Build();

if (args.Contains("--seed", StringComparer.OrdinalIgnoreCase))
{
    if (app.Environment.IsProduction())
    {
        Console.Error.WriteLine("Refusing to run development seed data in Production environment.");
        return;
    }

    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
    var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
    var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
    var devPassword = app.Configuration["Seed:DefaultPassword"];
    var inserted = await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, devPassword);
    Console.WriteLine(inserted
        ? "MDMS development seed data inserted/updated successfully."
        : "MDMS demo data already exists and is up-to-date. No rows were inserted.");
    return;
}

if (args.Contains("--verify-seed", StringComparer.OrdinalIgnoreCase))
{
    using var scope = app.Services.CreateScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
    var result = await MdmsSeedValidator.ValidateAsync(dbContext);
    foreach (var line in result.SummaryLines)
    {
        Console.WriteLine(line);
    }

    if (!result.Passed)
    {
        foreach (var failure in result.Failures)
        {
            Console.Error.WriteLine($"FAIL: {failure}");
        }
        Environment.ExitCode = 1;
    }
    else
    {
        Console.WriteLine("MDMS Phase 1 seed validation PASSED.");
    }
    return;
}

app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors(FrontendCorsPolicy);
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
