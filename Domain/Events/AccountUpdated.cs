using Domain.Accounts;

namespace Domain.Events;

public sealed record AccountUpdated(Guid AccountId, AccountStatus Status, DateTimeOffset OccurredAt) : IDomainEvent
{
    public Guid EventId { get; } = Guid.NewGuid();
}
