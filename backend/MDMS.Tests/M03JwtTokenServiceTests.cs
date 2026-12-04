using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MDMS.Application.Configuration;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Identity;
using Microsoft.Extensions.Options;

namespace MDMS.Tests;

public sealed class M03JwtTokenServiceTests
{
    private static readonly JwtOptions ValidOptions = new()
    {
        Issuer = "MDMS.API",
        Audience = "MDMS.Clients",
        SigningKey = "TestSigningKey_AtLeast32CharactersLong_2026!",
        AccessTokenLifetimeMinutes = 30
    };

    [Theory]
    [InlineData(1, MdmsRoles.ZoneAdmin)]
    [InlineData(2, MdmsRoles.Consumer)]
    [InlineData(53, MdmsRoles.EnterpriseAdmin)]
    public void GenerateAccessToken_IncludesExpectedIssuerAudienceExpiryAndMinimalClaims(int userId, string role)
    {
        var fixedNow = new DateTimeOffset(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);
        var timeProvider = new FixedTimeProvider(fixedNow);
        var service = new JwtTokenService(Options.Create(ValidOptions), timeProvider);

        var user = new User
        {
            Id = userId,
            Email = "user@example.com",
            FullName = "Test User",
            Status = "Active",
            PasswordHash = "sensitive-hash",
            SecurityStamp = "sensitive-stamp"
        };

        var result = service.GenerateAccessToken(user, role);

        Assert.False(string.IsNullOrWhiteSpace(result.AccessToken));
        Assert.Equal(fixedNow.UtcDateTime.AddMinutes(30), result.ExpiresAtUtc);
        Assert.Equal(1800, result.ExpiresInSeconds);

        var jwt = new JwtSecurityTokenHandler().ReadJwtToken(result.AccessToken);
        Assert.Equal(ValidOptions.Issuer, jwt.Issuer);
        Assert.Contains(ValidOptions.Audience, jwt.Audiences);
        Assert.Equal(userId.ToString(), jwt.Subject);
        Assert.Equal(role, jwt.Claims.First(c => c.Type == "role").Value);
        Assert.False(string.IsNullOrWhiteSpace(jwt.Id));

        var claimTypes = jwt.Claims.Select(c => c.Type).ToHashSet(StringComparer.OrdinalIgnoreCase);
        Assert.DoesNotContain("password", claimTypes);
        Assert.DoesNotContain("passwordHash", claimTypes);
        Assert.DoesNotContain("securityStamp", claimTypes);
        Assert.DoesNotContain(ClaimTypes.Email, claimTypes);
    }

    [Fact]
    public void GenerateAccessToken_InvalidInputsOrConfiguration_Throws()
    {
        var service = new JwtTokenService(Options.Create(ValidOptions));
        var validUser = new User { Id = 1, Email = "a@b.com", FullName = "A", Status = "Active" };

        Assert.Throws<ArgumentException>(() => service.GenerateAccessToken(new User { Id = 0 }, MdmsRoles.Consumer));
        Assert.Throws<ArgumentException>(() => service.GenerateAccessToken(validUser, "SuperAdmin"));

        var badOptions = new JwtOptions { Issuer = "", Audience = "MDMS.Clients", SigningKey = ValidOptions.SigningKey, AccessTokenLifetimeMinutes = 30 };
        var badService = new JwtTokenService(Options.Create(badOptions));
        Assert.Throws<InvalidOperationException>(() => badService.GenerateAccessToken(validUser, MdmsRoles.Consumer));
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
