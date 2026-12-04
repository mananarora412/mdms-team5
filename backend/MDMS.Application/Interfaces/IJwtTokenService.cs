using MDMS.Domain.Entities;

namespace MDMS.Application.Interfaces;

public sealed record GeneratedJwtToken(
    string AccessToken,
    DateTime ExpiresAtUtc,
    int ExpiresInSeconds);

public interface IJwtTokenService
{
    GeneratedJwtToken GenerateAccessToken(User user, string role);
}
