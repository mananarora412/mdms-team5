using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IAuthService
{
    Task<AuthResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task<AuthResult<AuthUserDto>> GetCurrentSessionAsync(int userId, CancellationToken cancellationToken = default);
}
