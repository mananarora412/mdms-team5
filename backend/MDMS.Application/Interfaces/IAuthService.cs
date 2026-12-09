using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IAuthService
{
    Task<AuthResult<LoginResponse>> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    Task<AuthResult<AuthUserDto>> GetCurrentSessionAsync(int userId, CancellationToken cancellationToken = default);

    Task<AuthResult<ClientConfigurationDto>> GetClientConfigurationAsync(CancellationToken cancellationToken = default);

    Task<AuthResult<ForgotPasswordResponse>> ForgotPasswordAsync(ForgotPasswordRequest request, CancellationToken cancellationToken = default);

    Task<AuthResult<PasswordActionResponse>> ResetPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);

    Task<AuthResult<PasswordActionResponse>> SetupPasswordAsync(ResetPasswordRequest request, CancellationToken cancellationToken = default);

    Task<AuthResult<SessionActivityResponse>> RecordActivityAsync(int userId, CancellationToken cancellationToken = default);
}
