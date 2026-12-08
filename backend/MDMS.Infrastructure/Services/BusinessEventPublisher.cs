using System.Text.Json;
using MDMS.Application.Events;
using MDMS.Application.Interfaces;
using MDMS.Domain.Entities;
using MDMS.Infrastructure.Persistence;

namespace MDMS.Infrastructure.Services;

/// <summary>
/// Stages durable BusinessEvents inside the caller's active DbContext transaction (M06.2).
/// </summary>
public sealed class BusinessEventPublisher(MdmsDbContext dbContext) : IBusinessEventPublisher
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public void Stage<TPayload>(BusinessEventEnvelope<TPayload> envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        if (string.IsNullOrWhiteSpace(envelope.EventId))
        {
            throw new ArgumentException("BusinessEvent EventId is required.", nameof(envelope));
        }

        if (string.IsNullOrWhiteSpace(envelope.EventType))
        {
            throw new ArgumentException("BusinessEvent EventType is required.", nameof(envelope));
        }

        dbContext.BusinessEvents.Add(new BusinessEvent
        {
            EventId = envelope.EventId.Trim(),
            EventType = envelope.EventType.Trim(),
            SchemaVersion = envelope.SchemaVersion > 0 ? envelope.SchemaVersion : 1,
            PayloadJson = JsonSerializer.Serialize(envelope.Payload, JsonOptions),
            CorrelationId = envelope.CorrelationId,
            OccurredAtUtc = envelope.OccurredAtUtc.Kind == DateTimeKind.Utc
                ? envelope.OccurredAtUtc
                : DateTime.SpecifyKind(envelope.OccurredAtUtc, DateTimeKind.Utc),
            Status = "Pending",
            AttemptCount = 0
        });
    }
}
