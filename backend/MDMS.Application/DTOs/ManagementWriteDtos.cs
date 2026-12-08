using System.ComponentModel.DataAnnotations;

namespace MDMS.Application.DTOs;

public sealed record CreateZoneAdminInlineRequest(
    [Required(ErrorMessage = "Administrator full name is required.")]
    [StringLength(150, ErrorMessage = "Full name cannot exceed 150 characters.")]
    string FullName,
    [Required(ErrorMessage = "Administrator email is required.")]
    [EmailAddress(ErrorMessage = "Administrator email must be a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    string Email,
    [StringLength(15, ErrorMessage = "Phone cannot exceed 15 characters.")]
    string? Phone = null,
    [StringLength(20, ErrorMessage = "ClientApp cannot exceed 20 characters.")]
    string? ClientApp = null);

public sealed record CreateZoneRequest(
    [Required(ErrorMessage = "Zone name is required.")]
    [StringLength(100, ErrorMessage = "Zone name cannot exceed 100 characters.")]
    string ZoneName,
    [StringLength(200, ErrorMessage = "Location cannot exceed 200 characters.")]
    string? Location = null,
    [StringLength(10, ErrorMessage = "Pincode cannot exceed 10 characters.")]
    string? Pincode = null,
    [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
    string? Description = null,
    [Range(-90, 90, ErrorMessage = "Latitude must be between -90 and 90.")]
    decimal? Latitude = null,
    [Range(-180, 180, ErrorMessage = "Longitude must be between -180 and 180.")]
    decimal? Longitude = null,
    [Range(1, int.MaxValue, ErrorMessage = "AdminUserId must be a positive integer.")]
    int? AdminUserId = null,
    CreateZoneAdminInlineRequest? NewAdmin = null);

public sealed record UpdateZoneRequest(
    [Required(ErrorMessage = "Zone name is required.")]
    [StringLength(100, ErrorMessage = "Zone name cannot exceed 100 characters.")]
    string ZoneName,
    [StringLength(200, ErrorMessage = "Location cannot exceed 200 characters.")]
    string? Location = null,
    [StringLength(10, ErrorMessage = "Pincode cannot exceed 10 characters.")]
    string? Pincode = null,
    [StringLength(500, ErrorMessage = "Description cannot exceed 500 characters.")]
    string? Description = null,
    [Range(-90, 90, ErrorMessage = "Latitude must be between -90 and 90.")]
    decimal? Latitude = null,
    [Range(-180, 180, ErrorMessage = "Longitude must be between -180 and 180.")]
    decimal? Longitude = null,
    [Range(1, int.MaxValue, ErrorMessage = "AdminUserId must be a positive integer.")]
    int? AdminUserId = null);

public sealed record UpdateZoneStatusRequest(
    [Required(ErrorMessage = "Status is required.")]
    string Status,
    [StringLength(300, ErrorMessage = "Reason cannot exceed 300 characters.")]
    string? Reason = null);

public sealed record ZoneDeactivationImpactDto(
    int ZoneId,
    string ZoneName,
    string CurrentStatus,
    int TotalMeters,
    int ActiveMeters,
    int PendingMeters,
    int DeactivatedMeters,
    int ActiveUsers,
    int ActiveConsumers);

public sealed record ZoneMutationResponse(
    ZoneDto Zone,
    string? AdminEmailDeliveryStatus = null,
    string? AdminEmailDeliveryMessage = null,
    int AffectedMeterCount = 0);

public sealed record CreateUserRequest(
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(150, ErrorMessage = "Full name cannot exceed 150 characters.")]
    string FullName,
    [Required(ErrorMessage = "Email is required.")]
    [EmailAddress(ErrorMessage = "Email must be a valid email address.")]
    [StringLength(150, ErrorMessage = "Email cannot exceed 150 characters.")]
    string Email,
    [StringLength(15, ErrorMessage = "Phone cannot exceed 15 characters.")]
    string? Phone = null,
    [Required(ErrorMessage = "Role is required.")]
    string Role = "Consumer",
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    int? ZoneId = null,
    [StringLength(20, ErrorMessage = "ClientApp cannot exceed 20 characters.")]
    string? ClientApp = null);

public sealed record UpdateUserRequest(
    [Required(ErrorMessage = "Full name is required.")]
    [StringLength(150, ErrorMessage = "Full name cannot exceed 150 characters.")]
    string FullName,
    [StringLength(15, ErrorMessage = "Phone cannot exceed 15 characters.")]
    string? Phone = null,
    string? Role = null,
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    int? ZoneId = null,
    DateTime? ExpectedUpdatedAt = null);

public sealed record UpdateUserStatusRequest(
    [Required(ErrorMessage = "Status is required.")]
    string Status,
    [StringLength(300, ErrorMessage = "Reason cannot exceed 300 characters.")]
    string? Reason = null);

public sealed record ResendSetupRequest(
    [StringLength(20, ErrorMessage = "ClientApp cannot exceed 20 characters.")]
    string? ClientApp = null);

public sealed record UserMutationResponse(
    UserDto User,
    string? EmailDeliveryStatus = null,
    string? EmailDeliveryMessage = null,
    int AffectedMeterCount = 0);

public sealed record CreateMeterRequest(
    [Required(ErrorMessage = "Meter number is required.")]
    [StringLength(50, ErrorMessage = "Meter number cannot exceed 50 characters.")]
    string MeterNumber,
    [Range(1, int.MaxValue, ErrorMessage = "OwnerUserId must be a positive integer.")]
    int OwnerUserId,
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    int? ZoneId = null,
    [StringLength(300, ErrorMessage = "Address cannot exceed 300 characters.")]
    string? Address = null,
    DateOnly? InstalledDate = null,
    [StringLength(50, ErrorMessage = "TariffCategory cannot exceed 50 characters.")]
    string? TariffCategory = null,
    string Status = "Active",
    [Range(0, double.MaxValue, ErrorMessage = "LastReading must be non-negative.")]
    decimal? LastReading = null,
    [Range(-90, 90, ErrorMessage = "Latitude must be between -90 and 90.")]
    decimal? Latitude = null,
    [Range(-180, 180, ErrorMessage = "Longitude must be between -180 and 180.")]
    decimal? Longitude = null);

public sealed record UpdateMeterRequest(
    [Required(ErrorMessage = "Meter number is required.")]
    [StringLength(50, ErrorMessage = "Meter number cannot exceed 50 characters.")]
    string MeterNumber,
    [Range(1, int.MaxValue, ErrorMessage = "OwnerUserId must be a positive integer.")]
    int OwnerUserId,
    [Range(1, int.MaxValue, ErrorMessage = "ZoneId must be a positive integer.")]
    int ZoneId,
    [StringLength(300, ErrorMessage = "Address cannot exceed 300 characters.")]
    string? Address = null,
    DateOnly? InstalledDate = null,
    [StringLength(50, ErrorMessage = "TariffCategory cannot exceed 50 characters.")]
    string? TariffCategory = null,
    [Range(0, double.MaxValue, ErrorMessage = "LastReading must be non-negative.")]
    decimal? LastReading = null,
    [Range(-90, 90, ErrorMessage = "Latitude must be between -90 and 90.")]
    decimal? Latitude = null,
    [Range(-180, 180, ErrorMessage = "Longitude must be between -180 and 180.")]
    decimal? Longitude = null);

public sealed record UpdateMeterStatusRequest(
    [Required(ErrorMessage = "Status is required.")]
    string Status,
    [StringLength(300, ErrorMessage = "Reason cannot exceed 300 characters.")]
    string? Reason = null);
