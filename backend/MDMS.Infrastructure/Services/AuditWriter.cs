using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MDMS.Infrastructure.Services;

public sealed class AuditWriter(
    MdmsDbContext dbContext,
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    ILogger<AuditWriter> logger) : IAuditWriter
{
    private const int MaxActionLength = 150;
    private const int MaxResourceLength = 150;
    private const int MaxStatusLength = 30;
    private const int MaxDetailsLength = 500;

    public void Add(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        dbContext.AuditLogs.Add(ToEntity(entry));
    }

    public async Task WriteIndependentAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var scopedDbContext = scope.ServiceProvider.GetRequiredService<MdmsDbContext>();
            scopedDbContext.AuditLogs.Add(ToEntity(entry));
            await scopedDbContext.SaveChangesAsync(cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "Failed to persist independent audit log entry for action {Action}.", entry.Action);
        }
    }

    private AuditLog ToEntity(AuditEntry entry)
    {
        return new AuditLog
        {
            UserId = entry.ActorUserId,
            Action = Truncate(entry.Action, MaxActionLength) ?? "UnknownAction",
            Resource = Truncate(entry.Resource, MaxResourceLength),
            Status = Truncate(entry.Status, MaxStatusLength) ?? "Unknown",
            Details = Truncate(entry.Details, MaxDetailsLength),
            Timestamp = entry.TimestampUtc ?? timeProvider.GetUtcNow().UtcDateTime
        };
    }

    private static string? Truncate(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        var trimmed = value.Trim();
        return trimmed.Length <= maxLength ? trimmed : trimmed[..maxLength];
    }
}
