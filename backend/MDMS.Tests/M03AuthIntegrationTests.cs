using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using MDMS.Application.DTOs;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using MDMS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Npgsql;

namespace MDMS.Tests;

public sealed class M03AuthWebAppFixture : IAsyncLifetime
{
    public const string TestSigningKey = "M03_Integration_Test_SigningKey_AtLeast32Chars_2026!";
    public const string TestIssuer = "MDMS.API.Test";
    public const string TestAudience = "MDMS.Clients.Test";
    public const string SeedPassword = "TestSeedPass@2026!";

    private readonly string _testDatabaseName = $"mdms_m03_test_{Guid.NewGuid():N}";
    public string TestConnectionString { get; private set; } = string.Empty;
    public WebApplicationFactory<Program> Factory { get; private set; } = null!;
    public HttpClient Client { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        var baseConnectionString = ResolveBaseConnectionString();
        var builder = new NpgsqlConnectionStringBuilder(baseConnectionString)
        {
            Database = _testDatabaseName
        };
        TestConnectionString = builder.ConnectionString;

        Factory = CreateFactory();
        Client = Factory.CreateClient();

        using var scope = Factory.Services.CreateScope();
        var dbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
        await dbContext.Database.MigrateAsync();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
        await MdmsDbSeeder.SeedAsync(dbContext, userManager, roleService, SeedPassword);
    }

    public async Task DisposeAsync()
    {
        Client.Dispose();
        await Factory.DisposeAsync();

        var adminBuilder = new NpgsqlConnectionStringBuilder(TestConnectionString)
        {
            Database = "postgres"
        };

        await using var conn = new NpgsqlConnection(adminBuilder.ConnectionString);
        await conn.OpenAsync();
        await using var terminateCmd = new NpgsqlCommand(
            $"SELECT pg_terminate_backend(pid) FROM pg_stat_activity WHERE datname = '{_testDatabaseName}' AND pid <> pg_backend_pid();",
            conn);
        await terminateCmd.ExecuteNonQueryAsync();

        await using var dropCmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_testDatabaseName}\";", conn);
        await dropCmd.ExecuteNonQueryAsync();
    }

    public WebApplicationFactory<Program> CreateFactory(Dictionary<string, string?>? overrides = null)
    {
        return new WebApplicationFactory<Program>().WithWebHostBuilder(builder =>
        {
            builder.UseEnvironment("Development");
            var settings = new Dictionary<string, string?>
            {
                ["ConnectionStrings:DefaultConnection"] = TestConnectionString,
                ["Jwt:Issuer"] = TestIssuer,
                ["Jwt:Audience"] = TestAudience,
                ["Jwt:SigningKey"] = TestSigningKey,
                ["Jwt:AccessTokenLifetimeMinutes"] = "60",
                ["AuthRateLimiting:LoginPermitLimit"] = "100",
                ["AuthRateLimiting:LoginWindowSeconds"] = "60"
            };

            if (overrides is not null)
            {
                foreach (var kvp in overrides)
                {
                    settings[kvp.Key] = kvp.Value;
                }
            }

            foreach (var kvp in settings)
            {
                builder.UseSetting(kvp.Key, kvp.Value);
            }
        });
    }

    private static string ResolveBaseConnectionString()
    {
        var envConn = Environment.GetEnvironmentVariable("ConnectionStrings__DefaultConnection");
        if (!string.IsNullOrWhiteSpace(envConn))
        {
            return envConn;
        }

        var config = new ConfigurationBuilder()
            .AddUserSecrets(typeof(Program).Assembly, optional: true)
            .Build();

        var secretConn = config.GetConnectionString("DefaultConnection");
        if (!string.IsNullOrWhiteSpace(secretConn))
        {
            return secretConn;
        }

        throw new InvalidOperationException(
            "Unable to resolve PostgreSQL connection string for M03 integration tests. " +
            "Set ConnectionStrings__DefaultConnection or MDMS.API User Secrets.");
    }
}

public sealed class M03AuthIntegrationTests(M03AuthWebAppFixture fixture) : IClassFixture<M03AuthWebAppFixture>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    [Theory]
    [InlineData("vikram.kulkarni@example.com", MdmsRoles.EnterpriseAdmin, null, null)]
    [InlineData("raghavendra.kamath@example.com", MdmsRoles.ZoneAdmin, 1, "Mangalore")]
    [InlineData("ananya.shenoy@example.com", MdmsRoles.Consumer, 1, "Mangalore")]
    public async Task Login_And_Me_Succeed_ForAllSeededRoles(
        string email,
        string expectedRole,
        int? expectedZoneId,
        string? expectedZoneName)
    {
        var loginResponse = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        Assert.Equal(HttpStatusCode.OK, loginResponse.StatusCode);

        var rawJson = await loginResponse.Content.ReadAsStringAsync();
        Assert.DoesNotContain("passwordHash", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("securityStamp", rawJson, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("concurrencyStamp", rawJson, StringComparison.OrdinalIgnoreCase);

        var payload = JsonSerializer.Deserialize<LoginResponse>(rawJson, JsonOptions);
        Assert.NotNull(payload);
        Assert.Equal("Bearer", payload!.TokenType);
        Assert.False(string.IsNullOrWhiteSpace(payload.AccessToken));
        Assert.True(payload.ExpiresInSeconds > 0);
        Assert.True(payload.User.UserId > 0);
        Assert.Equal(expectedRole, payload.User.Role);
        Assert.Equal(expectedZoneId, payload.User.ZoneId);
        Assert.Equal(expectedZoneName, payload.User.ZoneName);
        Assert.Equal("Active", payload.User.Status);

        using var meRequest = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        meRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", payload.AccessToken);
        var meResponse = await fixture.Client.SendAsync(meRequest);
        Assert.Equal(HttpStatusCode.OK, meResponse.StatusCode);

        var meUser = await meResponse.Content.ReadFromJsonAsync<AuthUserDto>(JsonOptions);
        Assert.NotNull(meUser);
        Assert.Equal(payload.User, meUser);
    }

    [Fact]
    public async Task Login_SupportsNormalizedEmailHandling()
    {
        var response = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("  ANANYA.SHENOY@EXAMPLE.COM  ", M03AuthWebAppFixture.SeedPassword));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var payload = await response.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(payload);
        Assert.Equal("ananya.shenoy@example.com", payload!.User.Email);
    }

    [Fact]
    public async Task Login_IncorrectPassword_And_UnknownEmail_ReturnGeneric401()
    {
        var wrongPassword = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("vikram.kulkarni@example.com", "WrongPass@123!"));
        var unknownEmail = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest("nonexistent.user@example.com", "WrongPass@123!"));

        Assert.Equal(HttpStatusCode.Unauthorized, wrongPassword.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, unknownEmail.StatusCode);

        var wrongDoc = JsonDocument.Parse(await wrongPassword.Content.ReadAsStringAsync()).RootElement;
        var unknownDoc = JsonDocument.Parse(await unknownEmail.Content.ReadAsStringAsync()).RootElement;

        Assert.Equal("invalid_credentials", wrongDoc.GetProperty("errorCode").GetString());
        Assert.Equal("invalid_credentials", unknownDoc.GetProperty("errorCode").GetString());
        Assert.Equal(wrongDoc.GetProperty("detail").GetString(), unknownDoc.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task Login_InvalidRequest_ReturnsValidationProblemDetails()
    {
        var response = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new { email = "not-an-email", password = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("application/problem+json", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task Login_DeactivatedAccount_IsRejected()
    {
        var email = $"deactivated.{Guid.NewGuid():N}@example.com";
        await CreateTestUserAsync(email, MdmsRoles.Consumer, status: "Deactivated", setPassword: true);

        var response = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("account_inactive", doc.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Login_AccountWithoutPassword_IsRejected()
    {
        var email = $"nopass.{Guid.NewGuid():N}@example.com";
        await CreateTestUserAsync(email, MdmsRoles.Consumer, status: "Pending", setPassword: false);

        var response = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("password_setup_required", doc.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Login_FailedAttemptTracking_LocksOutAccount_AndRejectsEvenValidPassword()
    {
        var email = $"lockout.{Guid.NewGuid():N}@example.com";
        var user = await CreateTestUserAsync(email, MdmsRoles.Consumer, status: "Active", setPassword: true);

        for (var attempt = 1; attempt <= 4; attempt++)
        {
            var failResponse = await fixture.Client.PostAsJsonAsync(
                "/api/auth/login",
                new LoginRequest(email, "WrongPass@123!"));
            Assert.Equal(HttpStatusCode.Unauthorized, failResponse.StatusCode);
        }

        // 5th failed attempt triggers Identity lockout
        var fifthResponse = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, "WrongPass@123!"));
        Assert.Equal(HttpStatusCode.Locked, fifthResponse.StatusCode);
        var lockedDoc = JsonDocument.Parse(await fifthResponse.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("account_locked", lockedDoc.GetProperty("errorCode").GetString());

        // Subsequent login with the correct password is still rejected while locked out
        var validWhileLocked = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        Assert.Equal(HttpStatusCode.Locked, validWhileLocked.StatusCode);

        using var scope = fixture.Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var reloaded = await userManager.FindByIdAsync(user.Id.ToString());
        Assert.NotNull(reloaded);
        Assert.True(await userManager.IsLockedOutAsync(reloaded!));
    }

    [Fact]
    public async Task Login_MissingRoleAssignment_IsRejected()
    {
        var email = $"norole.{Guid.NewGuid():N}@example.com";
        await CreateTestUserAsync(email, role: null, status: "Active", setPassword: true);

        var response = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);

        var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("invalid_role_assignment", doc.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Me_RejectsMissingInvalidExpiredAndTamperedTokens()
    {
        // Missing token
        var missingResponse = await fixture.Client.GetAsync("/api/auth/me");
        Assert.Equal(HttpStatusCode.Unauthorized, missingResponse.StatusCode);

        // Malformed token
        using var malformedReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        malformedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "not.a.jwt");
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.SendAsync(malformedReq)).StatusCode);

        // Invalid signature
        var wrongKeyToken = CreateCustomToken(2, MdmsRoles.Consumer, M03AuthWebAppFixture.TestIssuer, M03AuthWebAppFixture.TestAudience,
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10),
            "Different_SigningKey_AtLeast32Characters_2026!");
        using var wrongKeyReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        wrongKeyReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", wrongKeyToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.SendAsync(wrongKeyReq)).StatusCode);

        // Invalid issuer
        var wrongIssuerToken = CreateCustomToken(2, MdmsRoles.Consumer, "Wrong.Issuer", M03AuthWebAppFixture.TestAudience,
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10), M03AuthWebAppFixture.TestSigningKey);
        using var wrongIssuerReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        wrongIssuerReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", wrongIssuerToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.SendAsync(wrongIssuerReq)).StatusCode);

        // Invalid audience
        var wrongAudToken = CreateCustomToken(2, MdmsRoles.Consumer, M03AuthWebAppFixture.TestIssuer, "Wrong.Audience",
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10), M03AuthWebAppFixture.TestSigningKey);
        using var wrongAudReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        wrongAudReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", wrongAudToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.SendAsync(wrongAudReq)).StatusCode);

        // Expired token (beyond 30s clock skew)
        var expiredToken = CreateCustomToken(2, MdmsRoles.Consumer, M03AuthWebAppFixture.TestIssuer, M03AuthWebAppFixture.TestAudience,
            DateTime.UtcNow.AddMinutes(-10), DateTime.UtcNow.AddMinutes(-2), M03AuthWebAppFixture.TestSigningKey);
        using var expiredReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        expiredReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", expiredToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.SendAsync(expiredReq)).StatusCode);

        // Missing required claims (missing role)
        var missingRoleToken = CreateCustomToken(2, role: null, M03AuthWebAppFixture.TestIssuer, M03AuthWebAppFixture.TestAudience,
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10), M03AuthWebAppFixture.TestSigningKey);
        using var missingRoleReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me");
        missingRoleReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", missingRoleToken);
        Assert.Equal(HttpStatusCode.Unauthorized, (await fixture.Client.SendAsync(missingRoleReq)).StatusCode);
    }

    [Fact]
    public async Task Me_RejectsDeactivatedOrDeletedUserAfterTokenIssuance_AndUsesAuthoritativeDatabaseRole()
    {
        var email = $"sessioncheck.{Guid.NewGuid():N}@example.com";
        var user = await CreateTestUserAsync(email, MdmsRoles.Consumer, status: "Active", setPassword: true, zoneId: 1);

        var loginResp = await fixture.Client.PostAsJsonAsync(
            "/api/auth/login",
            new LoginRequest(email, M03AuthWebAppFixture.SeedPassword));
        Assert.Equal(HttpStatusCode.OK, loginResp.StatusCode);
        var login = await loginResp.Content.ReadFromJsonAsync<LoginResponse>(JsonOptions);
        Assert.NotNull(login);

        // Change role in DB after token issuance (token has stale 'Consumer' claim)
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
            var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();
            var dbUser = await userManager.FindByIdAsync(user.Id.ToString());
            Assert.NotNull(dbUser);
            await roleService.SetSingleRoleAsync(dbUser!, MdmsRoles.ZoneAdmin);
        }

        using (var meReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"))
        {
            meReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
            var meResp = await fixture.Client.SendAsync(meReq);
            Assert.Equal(HttpStatusCode.OK, meResp.StatusCode);
            var meUser = await meResp.Content.ReadFromJsonAsync<AuthUserDto>(JsonOptions);
            Assert.Equal(MdmsRoles.ZoneAdmin, meUser!.Role);
        }

        // Deactivate user in DB after token issuance
        using (var scope = fixture.Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            var dbUser = await db.Users.FirstAsync(u => u.Id == user.Id);
            dbUser.Status = "Deactivated";
            await db.SaveChangesAsync();
        }

        using (var deactivatedReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"))
        {
            deactivatedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", login!.AccessToken);
            var deactivatedResp = await fixture.Client.SendAsync(deactivatedReq);
            Assert.Equal(HttpStatusCode.Unauthorized, deactivatedResp.StatusCode);
        }

        // Deleted user token
        var deletedUserToken = CreateCustomToken(999999, MdmsRoles.Consumer, M03AuthWebAppFixture.TestIssuer, M03AuthWebAppFixture.TestAudience,
            DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(10), M03AuthWebAppFixture.TestSigningKey);
        using (var deletedReq = new HttpRequestMessage(HttpMethod.Get, "/api/auth/me"))
        {
            deletedReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", deletedUserToken);
            var deletedResp = await fixture.Client.SendAsync(deletedReq);
            Assert.Equal(HttpStatusCode.Unauthorized, deletedResp.StatusCode);
        }
    }

    [Fact]
    public async Task Login_RateLimit_Returns429_WhenExceeded()
    {
        using var rateLimitedFactory = fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["AuthRateLimiting:LoginPermitLimit"] = "2",
            ["AuthRateLimiting:LoginWindowSeconds"] = "60"
        });
        using var client = rateLimitedFactory.CreateClient();

        for (var i = 0; i < 2; i++)
        {
            var resp = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vikram.kulkarni@example.com", "WrongPass!"));
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);
        }

        var throttled = await client.PostAsJsonAsync("/api/auth/login", new LoginRequest("vikram.kulkarni@example.com", "WrongPass!"));
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        var doc = JsonDocument.Parse(await throttled.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("rate_limit_exceeded", doc.GetProperty("errorCode").GetString());
    }

    [Fact]
    public async Task Logout_ExistingPhase1Endpoints_And_OpenApiBearer_WorkAsExpected()
    {
        var logoutResp = await fixture.Client.PostAsync("/api/auth/logout", content: null);
        Assert.Equal(HttpStatusCode.OK, logoutResp.StatusCode);
        var logoutPayload = await logoutResp.Content.ReadFromJsonAsync<LogoutResponse>(JsonOptions);
        Assert.NotNull(logoutPayload);
        Assert.False(string.IsNullOrWhiteSpace(logoutPayload!.Message));

        // Business endpoints require authentication in M04+
        var zonesResp = await fixture.Client.GetAsync("/api/zones");
        Assert.Equal(HttpStatusCode.Unauthorized, zonesResp.StatusCode);

        // OpenAPI advertises Bearer scheme on /api/auth/me and /api/zones, not on /api/auth/login
        var openApiResp = await fixture.Client.GetAsync("/openapi/v1.json");
        Assert.Equal(HttpStatusCode.OK, openApiResp.StatusCode);
        var openApiDoc = JsonDocument.Parse(await openApiResp.Content.ReadAsStringAsync()).RootElement;

        var meOperation = openApiDoc.GetProperty("paths").GetProperty("/api/auth/me").GetProperty("get");
        Assert.True(meOperation.TryGetProperty("security", out var meSecurity));
        Assert.Contains("Bearer", meSecurity.ToString());

        var loginOperation = openApiDoc.GetProperty("paths").GetProperty("/api/auth/login").GetProperty("post");
        Assert.False(loginOperation.TryGetProperty("security", out _));

        var zonesPath = openApiDoc.GetProperty("paths").EnumerateObject()
            .First(p => string.Equals(p.Name, "/api/zones", StringComparison.OrdinalIgnoreCase)).Value;
        var zonesOperation = zonesPath.GetProperty("get");
        Assert.True(zonesOperation.TryGetProperty("security", out var zonesSecurity));
        Assert.Contains("Bearer", zonesSecurity.ToString());
    }

    [Fact]
    public void Startup_FailsValidation_WhenRequiredJwtConfigIsMissing()
    {
        using var invalidFactory = fixture.CreateFactory(new Dictionary<string, string?>
        {
            ["Jwt:SigningKey"] = ""
        });

        Assert.Throws<OptionsValidationException>(() => invalidFactory.CreateClient());
    }

    private async Task<User> CreateTestUserAsync(
        string email,
        string? role,
        string status,
        bool setPassword,
        int? zoneId = 1)
    {
        using var scope = fixture.Factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<User>>();
        var roleService = scope.ServiceProvider.GetRequiredService<SingleRoleAssignmentService>();

        var user = new User
        {
            UserName = email,
            Email = email,
            EmailConfirmed = setPassword,
            FullName = "M03 Test User",
            Status = status,
            ZoneId = role == MdmsRoles.EnterpriseAdmin ? null : zoneId,
            CreatedAt = DateTime.UtcNow
        };

        var createResult = setPassword
            ? await userManager.CreateAsync(user, M03AuthWebAppFixture.SeedPassword)
            : await userManager.CreateAsync(user);
        Assert.True(createResult.Succeeded, string.Join("; ", createResult.Errors.Select(e => e.Description)));

        if (!string.IsNullOrWhiteSpace(role))
        {
            var roleResult = await roleService.SetSingleRoleAsync(user, role);
            Assert.True(roleResult.Succeeded);
        }

        return user;
    }

    private static string CreateCustomToken(
        int userId,
        string? role,
        string issuer,
        string audience,
        DateTime notBeforeUtc,
        DateTime expiresUtc,
        string signingKey)
    {
        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, userId.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D"))
        };

        if (!string.IsNullOrWhiteSpace(role))
        {
            claims.Add(new Claim("role", role));
        }

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(signingKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var token = new JwtSecurityToken(issuer, audience, claims, notBeforeUtc, expiresUtc, credentials);
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
