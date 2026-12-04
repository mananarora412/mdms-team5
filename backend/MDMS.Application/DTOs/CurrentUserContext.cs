using MDMS.Domain.Constants;

namespace MDMS.Application.DTOs;

/// <summary>
/// Database-backed authenticated user context resolved once per HTTP request.
/// </summary>
public sealed record CurrentUserContext(
    int UserId,
    string Role,
    int? ZoneId,
    string Status)
{
    public bool IsEnterpriseAdmin => string.Equals(Role, MdmsRoles.EnterpriseAdmin, StringComparison.Ordinal);
    public bool IsZoneAdmin => string.Equals(Role, MdmsRoles.ZoneAdmin, StringComparison.Ordinal);
    public bool IsConsumer => string.Equals(Role, MdmsRoles.Consumer, StringComparison.Ordinal);
}
