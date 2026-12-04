using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

/// <summary>
/// Provides the database-backed authenticated user context for the current request.
/// </summary>
public interface ICurrentUserService
{
    CurrentUserContext? CurrentUser { get; }
    bool IsAuthenticated { get; }

    /// <summary>
    /// Returns the resolved active user context or throws <see cref="UnauthorizedAccessException"/>.
    /// </summary>
    CurrentUserContext GetRequiredUser();
}
