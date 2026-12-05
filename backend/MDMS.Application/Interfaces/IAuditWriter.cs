namespace MDMS.Application.Interfaces;

public sealed record AuditEntry(
    int? ActorUserId,
    string Action,
    string? Resource,
    string Status,
    string? Details = null,
    DateTime? TimestampUtc = null);

public interface IAuditWriter
{
    /// <summary>
    /// Stages an audit entry on the current DbContext so it commits atomically with the business mutation.
    /// </summary>
    void Add(AuditEntry entry);

    /// <summary>
    /// Persists an audit entry in an independent scope (for rejected/failed mutations or auth events).
    /// </summary>
    Task WriteIndependentAsync(AuditEntry entry, CancellationToken cancellationToken = default);
}
