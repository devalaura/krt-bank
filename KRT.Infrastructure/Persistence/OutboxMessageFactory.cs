using System.Text.Json;
using KRT.Domain.Events;

namespace KRT.Infrastructure.Persistence;

public static class OutboxMessageFactory
{
    public static OutboxMessage From(IDomainEvent domainEvent)
    {
        var type = domainEvent.GetType().Name;

        var content = JsonSerializer.Serialize(new
        {
            eventId = domainEvent.EventId,
            type,
            accountId = domainEvent.AccountId,
            status = domainEvent.Status.ToString(),
            occurredAt = domainEvent.OccurredAt.UtcDateTime
        });

        return new OutboxMessage(
            domainEvent.EventId, domainEvent.AccountId, type, content, domainEvent.OccurredAt);
    }
}
