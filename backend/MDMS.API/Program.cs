using MDMS.API.Configuration;
using MDMS.API.Middleware;
using MDMS.Domain.Entities;
using MDMS.Infrastructure;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Identity;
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
        options => JwtOptions.TryValidateBaseline(options, out _),
        "Jwt configuration is invalid. Ensure AccessTokenLifetimeMinutes > 0 and SigningKey is at least 32 characters if set.")
    .ValidateOnStart();

builder.Services
    .AddOptions<SmtpOptions>()
    .Bind(builder.Configuration.GetSection(SmtpOptions.SectionName))
    .Validate(
        options => SmtpOptions.TryValidateBaseline(options, out _),
        "Smtp configuration is invalid. Ensure Smtp:Port is between 1 and 65535.")
    .ValidateOnStart();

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
            "Shared ASP.NET Core Web API for MDMS. Phase 1 GET endpoints are currently unauthenticated; " +
            "JWT Bearer authentication and role/zone/customer authorization will be enforced in Phase 2 (M03–M04).";

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes["Bearer"] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = ParameterLocation.Header,
            Name = "Authorization",
            Description = "JWT Bearer token for Phase 2 authenticated endpoints (planned for M03–M04)."
        };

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
    app.MapOpenApi();
}
else
{
    app.UseHsts();
    app.UseHttpsRedirection();
}

app.UseCors(FrontendCorsPolicy);
app.UseAuthorization();
app.MapControllers();

app.Run();

public partial class Program;
