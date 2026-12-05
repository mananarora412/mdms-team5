using System.Globalization;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using MDMS.Application.Configuration;
using MDMS.Application.Interfaces;
using MDMS.Domain.Constants;
using MDMS.Domain.Entities;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace MDMS.Infrastructure.Identity;

public sealed class JwtTokenService(
    IOptions<JwtOptions> jwtOptions,
    TimeProvider? timeProvider = null) : IJwtTokenService
{
    private readonly JwtOptions _options = jwtOptions.Value;
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public GeneratedJwtToken GenerateAccessToken(User user, string role)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (user.Id <= 0)
        {
            throw new ArgumentException("User must have a valid positive integer ID.", nameof(user));
        }

        if (!MdmsRoles.IsValid(role))
        {
            throw new ArgumentException($"Invalid MDMS role '{role}'.", nameof(role));
        }

        if (!JwtOptions.TryValidateRequired(_options, out var validationError))
        {
            throw new InvalidOperationException(validationError);
        }

        var nowUtc = _timeProvider.GetUtcNow().UtcDateTime;
        var expiresAtUtc = nowUtc.AddMinutes(_options.AccessTokenLifetimeMinutes);
        var expiresInSeconds = _options.AccessTokenLifetimeMinutes * 60;

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString(CultureInfo.InvariantCulture)),
            new("role", role),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("D")),
            new(JwtRegisteredClaimNames.Iat, EpochTime.GetIntDate(nowUtc).ToString(CultureInfo.InvariantCulture), ClaimValueTypes.Integer64)
        };

        if (!string.IsNullOrEmpty(user.SecurityStamp))
        {
            claims.Add(new("sst", ComputeStampFingerprint(user.SecurityStamp)));
        }

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: nowUtc,
            expires: expiresAtUtc,
            signingCredentials: credentials);

        var accessToken = new JwtSecurityTokenHandler().WriteToken(token);
        return new GeneratedJwtToken(accessToken, expiresAtUtc, expiresInSeconds);
    }

    internal static string ComputeStampFingerprint(string securityStamp)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(securityStamp));
        return Convert.ToHexString(hash.AsSpan(0, 8));
    }
}
