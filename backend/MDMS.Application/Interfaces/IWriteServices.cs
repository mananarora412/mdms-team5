using MDMS.Application.DTOs;

namespace MDMS.Application.Interfaces;

public interface IZoneWriteService
{
    Task<MutationResult<ZoneMutationResponse>> CreateAsync(
        CreateZoneRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ZoneMutationResponse>> UpdateAsync(
        int zoneId,
        UpdateZoneRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ZoneDeactivationImpactDto>> GetDeactivationImpactAsync(
        int zoneId,
        CancellationToken cancellationToken = default);

    Task<MutationResult<ZoneMutationResponse>> UpdateStatusAsync(
        int zoneId,
        UpdateZoneStatusRequest request,
        CancellationToken cancellationToken = default);
}

public interface IUserWriteService
{
    Task<MutationResult<UserMutationResponse>> CreateAsync(
        CreateUserRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<UserMutationResponse>> UpdateAsync(
        int userId,
        UpdateUserRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<UserMutationResponse>> UpdateStatusAsync(
        int userId,
        UpdateUserStatusRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<UserMutationResponse>> ResendSetupLinkAsync(
        int userId,
        ResendSetupRequest? request,
        CancellationToken cancellationToken = default);
}

public interface IMeterWriteService
{
    Task<MutationResult<MeterDto>> CreateAsync(
        CreateMeterRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<MeterDto>> UpdateAsync(
        int meterId,
        UpdateMeterRequest request,
        CancellationToken cancellationToken = default);

    Task<MutationResult<MeterDto>> UpdateStatusAsync(
        int meterId,
        UpdateMeterStatusRequest request,
        CancellationToken cancellationToken = default);
}
