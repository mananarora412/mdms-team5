using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IProfileService
{
    Task<MutationResult<UserProfileDto>> GetProfileAsync(CancellationToken cancellationToken = default);

    Task<MutationResult<UserProfileDto>> UpdateProfileAsync(
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ChangePasswordResponse>> ChangePasswordAsync(
        ChangePasswordRequest request,
        CancellationToken cancellationToken = default);
}

public interface ISettingsWriteService
{
    Task<MutationResult<ZoneSettingDto>> UpdateZoneSettingAsync(
        int zoneId,
        UpdateZoneSettingRequest request,
        CancellationToken cancellationToken = default);

    Task<EnterpriseSettingDto?> GetCurrentEnterpriseSettingAsync(CancellationToken cancellationToken = default);

    Task<MutationResult<EnterpriseSettingDto>> UpdateEnterpriseSettingAsync(
        int? settingId,
        UpdateEnterpriseSettingRequest request,
        CancellationToken cancellationToken = default);
}

public interface INotificationOperationsService
{
    Task<IReadOnlyList<NotificationDto>> GetLatestForCurrentUserAsync(
        int limit = 10,
        CancellationToken cancellationToken = default);

    Task<UnreadCountDto> GetUnreadCountForCurrentUserAsync(CancellationToken cancellationToken = default);

    Task<MutationResult<NotificationActionResponse>> MarkAsReadAsync(
        int notificationId,
        CancellationToken cancellationToken = default);

    Task<MutationResult<MarkAllNotificationsReadResponse>> MarkAllAsReadAsync(
        CancellationToken cancellationToken = default);

    Task<MutationResult<UserNotificationPreferenceDto>> GetCurrentUserPreferencesAsync(
        CancellationToken cancellationToken = default);

    Task<MutationResult<UserNotificationPreferenceDto>> UpdatePreferencesAsync(
        int userId,
        UpdateNotificationPreferenceRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<UserUiPreferencesDto>> GetCurrentUserUiPreferencesAsync(
        CancellationToken cancellationToken = default);

    Task<MutationResult<UserUiPreferencesDto>> UpdateCurrentUserUiPreferencesAsync(
        UpdateUserUiPreferencesRequest request,
        CancellationToken cancellationToken = default);
}

public interface IAlertWriteService
{
    Task<MutationResult<AlertDto>> UpdateStatusAsync(
        int alertId,
        UpdateAlertStatusRequest request,
        CancellationToken cancellationToken = default);
}
