namespace MDMS.Web.Services.ApiClient;

// These records mirror the JSON returned by the backend. They intentionally live
// in the frontend project so MVC remains independent from backend assemblies.
public sealed record ZoneApiResponse(
    int ZoneId,
    string ZoneName,
    string? Location,
    string? Pincode,
    string? Description,
    string Status,
    DateTime? CreatedAt,
    int? AdminUserId);

public sealed record UserApiResponse(
    int UserId,
    string FullName,
    string Email,
    string? Phone,
    string Role,
    string Status,
    int? ZoneId,
    DateTime? CreatedAt);
